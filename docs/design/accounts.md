# Accounts and persistence

## Now (built)
- Characters persist in **Postgres** (`server/docker-compose.yml`, `crates/store`). The client keeps a random 64-bit **token** on the device (`PlayerPrefs`), sent in `Hello`; the server loads the saved character in a background task (the tick loop never waits on the database) and saves about once a minute, when a player leaves, and on shutdown (Ctrl-C).
- Saved: class, level, xp, position, inventory, equipment, weapon mastery, finished quests, flags, stance. Not saved yet: quests in progress (they restart).
- A failed load never creates a fresh character (that would overwrite the real one): the client just retries `Hello`.
- Without `DATABASE_URL` the server runs in memory only. The Mac client passes the local dev URL to the server it launches.
- The token is only an interim identity: whoever has it owns the character. It is replaced by accounts before any release.

## Built: register and login (email + password)
- HTTP on `LEMURIAN_HTTP` (default 127.0.0.1:7778): `POST /api/register`, `POST /api/login`, and a web page at `/`. Argon2id hashes, unique case-insensitive email, 8-128 character passwords, 10 attempts per minute per IP, an unknown email costs the same time as a wrong password. Login returns the account's character token; the game stores it and uses it in `Hello`.
- In game: the account box on the title screen (sign in, register, sign out); guests keep using the device token. Without HTTPS this is for local development only.
- Not built: email verification, password reset, linking an existing guest character to a new account, passkeys (Face ID).

## Planned (owner, Nov 1)
- Registration on the website or inside the game; both create the same account.
- Face ID is **optional**: only for players who turn it on. Implement it as a **passkey** (WebAuthn platform authenticator): the biometric never leaves the device, the server stores only a public key. Email plus password (or a magic link) remains the default login.
- "Face verification" at registration (proof of a real person) is a separate, optional step through an eKYC provider with liveness check. Rule: **never store face images or templates ourselves**; keep only the provider's pass/fail result and a reference id. Face data is sensitive personal data under Indonesia's PDP law (UU 27/2022): needs explicit consent, a purpose statement, and a deletion path. Decide with a lawyer before building.
- Migration: an account links existing tokens to a character (`characters.token` stays as the key; add `accounts` and `account_characters` tables).
