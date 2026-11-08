//! Character probe: joins with a saved token and prints what the server restored, so a persistence test can
//! compare a character before and after a real server restart.
//! Usage: LEMURIAN_TOKEN=<dec> [LEMURIAN_CLASS=<1..6>] [LEMURIAN_SERVER=127.0.0.1:7777]
//!        [LEMURIAN_ATTUNE=<npc>,<uid>] [LEMURIAN_MINE=<node>] [LEMURIAN_SPIRIT=<action 0|1|2>]
//!        probe [seconds]
use protocol::{decode, encode, ClientMsg, ServerMsg};
use std::time::Duration;
use tokio::net::UdpSocket;

#[tokio::main]
async fn main() -> std::io::Result<()> {
    let server = std::env::var("LEMURIAN_SERVER").unwrap_or_else(|_| "127.0.0.1:7777".into());
    let class: u16 = std::env::var("LEMURIAN_CLASS")
        .ok()
        .and_then(|v| v.parse().ok())
        .unwrap_or(1);
    let token: u64 = std::env::var("LEMURIAN_TOKEN")
        .ok()
        .and_then(|v| v.parse().ok())
        .expect("LEMURIAN_TOKEN is required: the probe is for a saved character");
    let secs: u64 = std::env::args()
        .nth(1)
        .and_then(|v| v.parse().ok())
        .unwrap_or(3);
    let name = format!("probe{token:x}");
    // Attune one named bag instance: the uid is printed beside every item below, so a restart can prove the
    // grade stayed on the same piece rather than on "the first sword".
    let attune: Option<(u16, u32)> = std::env::var("LEMURIAN_ATTUNE").ok().and_then(|v| {
        let mut p = v.split(',').map(|p| p.trim());
        let npc = p.next()?.parse::<u16>().ok()?;
        let uid = p.next()?.parse::<u32>().ok()?;
        (uid != 0 && p.next().is_none()).then_some((npc, uid))
    });
    // Start a channel at a Vein node (mining): pair it with LEMURIAN_DEV_SPAWN on the server to be in reach.
    let mine: Option<u16> = std::env::var("LEMURIAN_MINE").ok().and_then(|v| v.trim().parse().ok());
    // One spirit act (0 bind/wake, 1 release, 2 rite) once the server has sent its site.
    let spirit_action: Option<u8> = std::env::var("LEMURIAN_SPIRIT").ok().and_then(|v| v.trim().parse().ok());
    let mut spirit_sent = false;

    let sock = UdpSocket::bind("127.0.0.1:0").await?;
    sock.connect(&server).await?;
    sock.send(&encode(&ClientMsg::Hello {
        name: name.clone(),
        class,
        token,
        app: [0; 7],
    }))
    .await?;

    let mut buf = [0u8; 1500];
    let mut items: Vec<String> = Vec::new();
    let mut quests: Vec<String> = Vec::new();
    let mut me = String::new();
    let mut attuned = false;
    let mut mining = false;
    let deadline = tokio::time::Instant::now() + Duration::from_secs(secs);
    while tokio::time::Instant::now() < deadline {
        let left = deadline - tokio::time::Instant::now();
        let Ok(Ok(n)) = tokio::time::timeout(left, sock.recv(&mut buf)).await else {
            break;
        };
        match decode::<ServerMsg>(&buf[..n]) {
            Some(ServerMsg::Welcome { id }) => println!("welcome id={id}"),
            Some(ServerMsg::SelfState {
                hp, max_hp, level, xp, xp_next, energy, job_tier, ..
            }) => {
                me = format!(
                    "self hp={hp}/{max_hp} level={level} xp={xp}/{xp_next} energy={energy} job_tier={job_tier}"
                );
                if let (Some((npc, uid)), false) = (attune, attuned) {
                    sock.send(&encode(&ClientMsg::Attune { seq: 2, npc, uid })).await?;
                    attuned = true;
                }
                if let (Some(node), false) = (mine, mining) {
                    let target = content::story::NODE_BASE + node as u32;
                    sock.send(&encode(&ClientMsg::Interact { seq: 3, target })).await?;
                    mining = true;
                }
            }
            Some(ServerMsg::Wallet { kepeng }) => println!("wallet {kepeng}"),
            Some(ServerMsg::Bags { owned }) => println!("bags {owned}"),
            Some(ServerMsg::Inventory { items: chunk, .. }) => {
                items.extend(chunk.into_iter().map(|i| format!("{} x{} uid={}", i.id, i.count, i.uid)));
            }
            Some(ServerMsg::Equipment { slots }) => println!("equipment {slots:?}"),
            Some(ServerMsg::Grades { equip, bag }) => println!("grades equip={equip:?} bag={bag:?}"),
            Some(ServerMsg::AttuneResult { item, grade, result, text }) => {
                println!("attune item={item} grade={grade} result={result} text={text}")
            }
            Some(ServerMsg::QuestLog {
                quest,
                title,
                progress,
                goal,
                status,
                ..
            }) => quests.push(format!("{quest} [{title}] {progress}/{goal} status={status}")),
            Some(ServerMsg::SpiritRules { site, .. }) => {
                println!("spirit rules site={site}");
                if let (Some(action), false) = (spirit_action, spirit_sent) {
                    sock.send(&encode(&ClientMsg::Spirit { seq: 4, site, action }))
                        .await?;
                    spirit_sent = true;
                }
            }
            Some(ServerMsg::SpiritState { vessel, bond, strain, bound, rank, ready_secs }) => println!(
                "spirit vessel={vessel} bond={bond} strain={strain} bound={bound} rank={rank} ready={ready_secs}s"
            ),
            Some(ServerMsg::SpiritResult { action, result, bond, text, .. }) => {
                println!("spirit result action={action} result={result} bond={bond} text={text}")
            }
            Some(ServerMsg::SpiritAura { id, vessel, rank }) => {
                println!("spirit aura id={id} vessel={vessel} rank={rank}")
            }
            Some(ServerMsg::Notice { text, .. }) => println!("notice {text}"),
            _ => {}
        }
    }
    if me.is_empty() {
        eprintln!("no SelfState: the server never accepted {name}");
        std::process::exit(1);
    }
    println!("{me}");
    items.sort();
    for i in &items {
        println!("item {i}");
    }
    quests.sort();
    for q in &quests {
        println!("quest {q}");
    }
    Ok(())
}
