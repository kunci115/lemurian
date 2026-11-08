//! Accounts over HTTP: register and log in with email + password. Passwords are hashed with argon2id; the server never
//! stores or logs them. Login hands back the character token the game client then uses in `Hello` (an interim bearer
//! secret, see docs/design/accounts.md). Put it behind HTTPS (reverse proxy) outside local development.

use argon2::password_hash::{rand_core::OsRng, PasswordHash, PasswordHasher, PasswordVerifier, SaltString};
use argon2::Argon2;
use axum::{
    extract::{ConnectInfo, State},
    http::StatusCode,
    response::Html,
    routing::{get, post},
    Json, Router,
};
use serde::{Deserialize, Serialize};
use std::{
    collections::HashMap,
    net::{IpAddr, SocketAddr},
    sync::{Arc, Mutex},
    time::{Duration, Instant},
};
use store::{Account, CreateResult, Store};

const MAX_ATTEMPTS: u32 = 60;
const WINDOW: Duration = Duration::from_secs(60);

pub struct AppState {
    store: Arc<Store>,
    attempts: Mutex<HashMap<IpAddr, (u32, Instant)>>,
    /// Verified against when the email is unknown so a missing account costs the same time as a wrong password.
    dummy_hash: String,
}

#[derive(Deserialize)]
pub struct Creds {
    email: String,
    password: String,
}

#[derive(Serialize)]
pub struct Granted {
    /// The character token as a decimal string (JavaScript cannot hold a u64).
    token: String,
    email: String,
}

#[derive(Deserialize)]
pub struct TokenReq {
    token: String,
}

/// Does a saved character exist for this token, and what is it? (class, level and appearance for the character card)
#[derive(Serialize, Default)]
pub struct CharInfo {
    exists: bool,
    class: u16,
    level: u32,
    app: [u8; 7],
}

#[derive(Serialize)]
pub struct Failure {
    error: &'static str,
}

#[derive(Debug, PartialEq)]
pub enum AuthError {
    BadEmail,
    WeakPassword,
    EmailTaken,
    Invalid,
    Busy,
    Internal,
}

impl AuthError {
    fn status(&self) -> (StatusCode, &'static str) {
        match self {
            AuthError::BadEmail => (StatusCode::BAD_REQUEST, "Enter a valid email address."),
            AuthError::WeakPassword => (StatusCode::BAD_REQUEST, "The password needs 8 to 128 characters."),
            AuthError::EmailTaken => (StatusCode::CONFLICT, "That email is already registered."),
            AuthError::Invalid => (StatusCode::UNAUTHORIZED, "Wrong email or password."),
            AuthError::Busy => (StatusCode::TOO_MANY_REQUESTS, "Too many attempts. Wait a minute."),
            AuthError::Internal => (StatusCode::INTERNAL_SERVER_ERROR, "Something went wrong. Try again."),
        }
    }
}

pub fn normalise_email(raw: &str) -> Result<String, AuthError> {
    let e = raw.trim().to_lowercase();
    let ok = e.len() <= 254
        && e.split_once('@').map_or(false, |(l, d)| !l.is_empty() && d.contains('.') && !d.starts_with('.') && !d.ends_with('.') && !d.contains("..") && !e.contains(char::is_whitespace));
    if ok {
        Ok(e)
    } else {
        Err(AuthError::BadEmail)
    }
}

fn check_password(p: &str) -> Result<(), AuthError> {
    let n = p.chars().count();
    if (8..=128).contains(&n) {
        Ok(())
    } else {
        Err(AuthError::WeakPassword)
    }
}

fn hash(password: &str) -> Result<String, AuthError> {
    let salt = SaltString::generate(&mut OsRng);
    Argon2::default().hash_password(password.as_bytes(), &salt).map(|h| h.to_string()).map_err(|_| AuthError::Internal)
}

fn verify(password: &str, stored: &str) -> bool {
    PasswordHash::new(stored).map_or(false, |h| Argon2::default().verify_password(password.as_bytes(), &h).is_ok())
}

pub async fn register(state: &AppState, email: &str, password: &str) -> Result<Granted, AuthError> {
    let email = normalise_email(email)?;
    check_password(password)?;
    let pw = password.to_string();
    let pw_hash = tokio::task::spawn_blocking(move || hash(&pw)).await.map_err(|_| AuthError::Internal)??;
    let char_token = rand::random::<u64>() | 1; // never 0 (0 means "no persistence")
    let acc = Account { email: email.clone(), pw_hash, char_token };
    match state.store.create_account(&acc).await.map_err(|e| {
        tracing::error!("create_account: {e}");
        AuthError::Internal
    })? {
        CreateResult::Created => Ok(Granted { token: char_token.to_string(), email }),
        CreateResult::EmailTaken => Err(AuthError::EmailTaken),
    }
}

pub async fn login(state: &AppState, email: &str, password: &str) -> Result<Granted, AuthError> {
    let email = normalise_email(email).map_err(|_| AuthError::Invalid)?;
    let found = state.store.account(&email).await.map_err(|e| {
        tracing::error!("account lookup: {e}");
        AuthError::Internal
    })?;
    let (stored, token) = match &found {
        Some(a) => (a.pw_hash.clone(), Some(a.char_token)),
        None => (state.dummy_hash.clone(), None),
    };
    let pw = password.to_string();
    let good = tokio::task::spawn_blocking(move || verify(&pw, &stored)).await.map_err(|_| AuthError::Internal)?;
    match (good, token) {
        (true, Some(t)) => Ok(Granted { token: t.to_string(), email }),
        _ => Err(AuthError::Invalid),
    }
}

fn throttled(state: &AppState, ip: IpAddr) -> bool {
    let mut g = state.attempts.lock().unwrap();
    let now = Instant::now();
    g.retain(|_, (_, t)| now.duration_since(*t) < WINDOW);
    let e = g.entry(ip).or_insert((0, now));
    e.0 += 1;
    e.0 > MAX_ATTEMPTS
}

async fn handle(
    state: Arc<AppState>,
    ip: IpAddr,
    creds: Creds,
    is_register: bool,
) -> Result<Json<Granted>, (StatusCode, Json<Failure>)> {
    let fail = |e: AuthError| {
        let (code, msg) = e.status();
        (code, Json(Failure { error: msg }))
    };
    if throttled(&state, ip) {
        return Err(fail(AuthError::Busy));
    }
    let r = if is_register { register(&state, &creds.email, &creds.password).await } else { login(&state, &creds.email, &creds.password).await };
    r.map(Json).map_err(fail)
}

pub async fn character(state: &AppState, token: &str) -> Result<CharInfo, AuthError> {
    let Ok(t) = token.parse::<u64>() else { return Ok(CharInfo::default()) };
    if t == 0 {
        return Ok(CharInfo::default());
    }
    match state.store.load(t).await.map_err(|e| {
        tracing::error!("character lookup: {e}");
        AuthError::Internal
    })? {
        Some(d) => Ok(CharInfo { exists: true, class: d.class, level: d.level, app: d.app }),
        None => Ok(CharInfo::default()),
    }
}

pub fn router(store: Arc<Store>) -> Router {
    let dummy_hash = hash("not-a-real-password").expect("hash");
    let state = Arc::new(AppState { store, attempts: Mutex::new(HashMap::new()), dummy_hash });
    Router::new()
        .route("/", get(|| async { Html(PAGE) }))
        .route(
            "/api/register",
            post(|State(s): State<Arc<AppState>>, ConnectInfo(a): ConnectInfo<SocketAddr>, Json(c): Json<Creds>| async move { handle(s, a.ip(), c, true).await }),
        )
        .route(
            "/api/login",
            post(|State(s): State<Arc<AppState>>, ConnectInfo(a): ConnectInfo<SocketAddr>, Json(c): Json<Creds>| async move { handle(s, a.ip(), c, false).await }),
        )
        .route(
            "/api/character",
            post(|State(s): State<Arc<AppState>>, ConnectInfo(a): ConnectInfo<SocketAddr>, Json(c): Json<TokenReq>| async move {
                if throttled(&s, a.ip()) {
                    let (code, msg) = AuthError::Busy.status();
                    return Err((code, Json(Failure { error: msg })));
                }
                character(&s, &c.token).await.map(Json).map_err(|e| {
                    let (code, msg) = e.status();
                    (code, Json(Failure { error: msg }))
                })
            }),
        )
        .route(
            "/api/character/delete",
            post(|State(s): State<Arc<AppState>>, ConnectInfo(a): ConnectInfo<SocketAddr>, Json(c): Json<TokenReq>| async move {
                if throttled(&s, a.ip()) {
                    let (code, msg) = AuthError::Busy.status();
                    return Err((code, Json(Failure { error: msg })));
                }
                if let Ok(t) = c.token.parse::<u64>() {
                    if t != 0 {
                        if let Err(e) = s.store.delete_character(t).await {
                            tracing::error!("delete character: {e}");
                            let (code, msg) = AuthError::Internal.status();
                            return Err((code, Json(Failure { error: msg })));
                        }
                    }
                }
                Ok(Json(CharInfo::default()))
            }),
        )
        .with_state(state)
}

pub async fn serve(addr: &str, store: Arc<Store>) {
    match tokio::net::TcpListener::bind(addr).await {
        Ok(l) => {
            tracing::info!("accounts on http://{addr}");
            if let Err(e) = axum::serve(l, router(store).into_make_service_with_connect_info::<SocketAddr>()).await {
                tracing::error!("accounts server ended: {e}");
            }
        }
        Err(e) => tracing::error!("accounts: cannot bind {addr}: {e}"),
    }
}

/// The website sign-up/login page. After a successful login it shows the token to paste into the game (or the game does it itself).
const PAGE: &str = r#"<!doctype html><html lang="id"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Lemurian - Akun</title>
<style>body{font-family:system-ui,sans-serif;background:#0b1a22;color:#e8f4f2;display:grid;place-items:center;min-height:100vh;margin:0}
main{background:#12303a;padding:28px 32px;border:1px solid #6fb7b0;border-radius:12px;width:min(92vw,380px)}
h1{margin:0 0 4px;font-size:22px;color:#f0d78c}p{margin:0 0 16px;opacity:.8;font-size:14px}
input{width:100%;box-sizing:border-box;padding:10px;margin:6px 0;border-radius:8px;border:1px solid #6fb7b0;background:#0b1a22;color:inherit}
button{width:48%;padding:10px;margin-top:10px;border:0;border-radius:8px;background:#6fb7b0;color:#0b1a22;font-weight:700;cursor:pointer}
#msg{margin-top:14px;min-height:20px;font-size:14px}</style>
<main><h1>Lemurian</h1><p>Daftar atau masuk untuk menyimpan karakter kamu.</p>
<input id="e" type="email" placeholder="Email" autocomplete="email">
<input id="p" type="password" placeholder="Kata sandi (min. 8 karakter)" autocomplete="current-password">
<button onclick="go('login')">Masuk</button> <button onclick="go('register')">Daftar</button>
<div id="msg"></div></main>
<script>async function go(k){const m=document.getElementById('msg');m.textContent='...';
try{const r=await fetch('/api/'+k,{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify({email:e.value,password:p.value})});
const j=await r.json();m.textContent=r.ok?('Berhasil. Buka game dan masuk dengan email ini.'):j.error;}catch(x){m.textContent='Server tidak terjangkau.'}}</script></html>"#;

#[cfg(test)]
mod tests {
    use super::*;

    fn state() -> AppState {
        AppState { store: Arc::new(Store::memory()), attempts: Mutex::new(HashMap::new()), dummy_hash: hash("x-dummy-password").unwrap() }
    }

    #[test]
    fn emails_and_passwords_are_validated() {
        assert_eq!(normalise_email("  Rino@Example.ID ").unwrap(), "rino@example.id");
        for bad in ["", "noat", "@x.id", "a@b", "a@.id", "a b@c.id", "a@b..id"] {
            assert_eq!(normalise_email(bad), Err(AuthError::BadEmail), "{bad}");
        }
        assert_eq!(check_password("short"), Err(AuthError::WeakPassword));
        assert!(check_password("long enough pw").is_ok());
        assert_eq!(check_password(&"x".repeat(129)), Err(AuthError::WeakPassword));
    }

    #[tokio::test]
    async fn register_then_login_round_trip_with_one_character_per_account() {
        let s = state();
        let a = register(&s, "Hero@Sundara.id", "korosi-kristal-9").await.unwrap();
        assert_ne!(a.token, "0");
        assert!(matches!(register(&s, "hero@sundara.id", "another-pass-1").await, Err(AuthError::EmailTaken)), "email is case-insensitive unique");
        let b = login(&s, "hero@sundara.id", "korosi-kristal-9").await.unwrap();
        assert_eq!(a.token, b.token, "the account owns one stable character token");
        assert!(matches!(login(&s, "hero@sundara.id", "wrong-password").await, Err(AuthError::Invalid)));
        assert!(matches!(login(&s, "nobody@sundara.id", "korosi-kristal-9").await, Err(AuthError::Invalid)), "unknown email looks the same as a wrong password");
        let stored = s.store.account("hero@sundara.id").await.unwrap().unwrap();
        assert!(stored.pw_hash.starts_with("$argon2"), "only the hash is stored");
        assert!(!stored.pw_hash.contains("korosi"));
    }

    #[tokio::test]
    async fn character_lookup_reports_saved_characters_only() {
        let s = state();
        assert!(!character(&s, "123").await.unwrap().exists);
        assert!(!character(&s, "not-a-number").await.unwrap().exists);
        assert!(!character(&s, "0").await.unwrap().exists);
        let d = store::SaveData { version: store::SAVE_VERSION, class: 4, level: 3, app: [1, 2, 3, 4, 1, 0, 2], ..Default::default() };
        s.store.save(555, &d).await.unwrap();
        let c = character(&s, "555").await.unwrap();
        assert!(c.exists && c.class == 4 && c.level == 3 && c.app == [1, 2, 3, 4, 1, 0, 2]);
    }

    #[test]
    fn login_attempts_are_throttled_per_ip() {
        let s = state();
        let ip: IpAddr = "10.1.1.1".parse().unwrap();
        for _ in 0..MAX_ATTEMPTS {
            assert!(!throttled(&s, ip));
        }
        assert!(throttled(&s, ip));
        assert!(!throttled(&s, "10.1.1.2".parse().unwrap()), "other addresses are unaffected");
    }
}
