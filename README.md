# Haptics Game

A co-op haptics-driven fantasy game built in Unity (URP) where players are lost between realms and must work together to repair a broken portal and find their way home. Haptic feedback (vest vibration) is woven through navigation, skill checks, and puzzle solving.

## Premise

You wake up dropped into an unfamiliar fantasy world. Twisting paths lead off in every direction — and you're not the only one who landed here. Other beings have also found themselves stuck at this crossroads between realms.

To get home, you must **repair the broken artifact** that powers the portal back to where you came from. The portal exists somewhere on the map, but it's broken and dormant — you'll need to find it first, then gather the materials to fix it.

But beware: not every being you meet here means well, and not every shortcut is what it seems.

## The Long-Term Story (north-star reference)

> This is the full vision. The current build only implements a slice of it (see [Current Scope](#current-scope) below).

You spawn on a beach. **Jimmy**, a friendly NPC, is standing next to you. He hands you a **beeper** that flashes — and vibrates the haptic vest — faster as you get closer to the portal. You find the portal, but it's broken. Hint: go back to Jimmy.

Jimmy reveals his dad taught him how the portal was built. He gives you a list of materials to gather across the map (wood, stone, fish, berries), unlocks zones on the **minimap**, and tells you about his two brothers:

- **Timmy** — walks a path near the berries. Holds a **moonstone** the portal needs. Trades it for 5 berries.
- **Billy** — the shaman, stands in one place. Needed to actually power the portal. Asks for 5 fruits too. Found using **special glasses** + the beeper.

Material collection happens via **Dead-by-Daylight–style skill checks**: walk up to a rock to mine, a fish to catch, a tree for branches. Hit the skill check → get the item (need 5 per type). Miss → the vest vibrates as a fail signal.

Once all materials are gathered and brought back, the portal activates and the game ends.

### Twists

- **Distorted rifts** — portions of the map can pull you into a distorted version of itself, where the beings are hostile.
- **Black market betrayal** — one NPC offers a cheaper way home for a single player. If a player takes the deal, the NPC takes the resources and vanishes; the other player(s) get stuck.
- **AI companion** — like the "def guy" in *Sons of the Forest*, a third "player" who can be directed by showing a notebook with instructions.
- **Levels** — same map, progressively requires more materials, with color-scheme shifts as the rift deepens.

## Current Scope

The build right now focuses on the **infrastructure** that the story needs, not the gameplay above. Skill checks, minigames, the beeper, the portal, the minimap unlock, the rift, and the betrayal mechanic are **not implemented yet** — they're future work.

What's in:

- ✅ First-person movement, look, sprint, jump, crouch (FishNet networked)
- ✅ Networked multiplayer player spawning (FishNet)
- ✅ In-game menu (Escape)
- ✅ Quest log UI (Tab)
- ✅ NPCs as static, interactable beings
- ✅ Proximity-based "Press E to talk" prompt
- ✅ Dialog system with clickable choices
- ✅ Quest system with status tracking (NotStarted / Active / Completed)
- ✅ Quests added to the player's log via dialog choices

What's stubbed for later:

- ⏳ Haptic vest integration (vibration signals)
- ⏳ Beeper / portal proximity
- ⏳ Material collection (skill checks)
- ⏳ Quest objectives & progress (e.g. 3/5 logs)
- ⏳ Minimap zone reveal
- ⏳ Distorted-rift mechanic
- ⏳ Black market betrayal branch
- ⏳ AI companion

## NPCs (current build)

Four NPCs, each gives one collection quest via dialog. No collection gameplay yet — quest just sits in the log as `Active` after dialog.

| NPC          | Location (suggested) | Quest                      | Quest ID         |
| ------------ | -------------------- | -------------------------- | ---------------- |
| Woodcutter   | Forest               | Collect 5 logs             | `quest_wood`     |
| Miner        | Rocky / mining area  | Collect 5 stones           | `quest_stone`    |
| Fisher       | Pond / shore         | Catch 5 fish               | `quest_fish`     |
| Berry Picker | Berry patch          | Pick 5 berries             | `quest_berries`  |

Each NPC gets up to **three dialog trees**:

- **Before quest** — shown when the player has never accepted the quest (greeting, offer, Accept / Decline)
- **During quest** — shown when the quest is already `Active` ("still working on it?" reminders)
- **After quest** — shown when the quest is `Completed` ("thanks for your help!")

Any tree can be left empty; the dialog system falls back gracefully.

## Player Flow

```
spawn ─▶ explore ─▶ walk near NPC ──┐
                                    │
        ┌───────────────────────────┘
        ▼
"Press E to talk to {Name}"
        │
        ▼ (player presses E)
Dialog opens (bottom of screen)
        │
        ▼ (player clicks a choice)
Choice may: advance the dialog, give a quest, complete a quest, or close
        │
        ▼ (dialog ends)
Quest appears in Quest log (Tab)
        │
        ▼
Player walks away, replays at any NPC, dialog state respects quest status
```

Player movement is **not locked** during dialog — you can keep walking. The cursor unlocks so you can click choices; the camera stops following the mouse while a dialog is open.

## Controls

| Action       | Key / Button       |
| ------------ | ------------------ |
| Move         | WASD / Left stick  |
| Look         | Mouse / Right stick |
| Sprint       | Shift / L3         |
| Jump         | Space / A          |
| Crouch       | C / B              |
| Interact     | E / Y (North)      |
| In-game menu | Escape             |
| Quest log    | Tab                |
| Attack       | Mouse 1 / X        |

## Tech Stack

- **Engine** — Unity (URP)
- **Networking** — FishNet (host/client model, `NetworkBehaviour` on player)
- **Input** — Unity Input System (action asset at `Assets/InputSystem_Actions.inputactions`, generated `Controller.cs`)
- **UI** — UI Toolkit (UXML + USS, runtime-spawned `UIDocument`s via `*Bootstrap` static classes)
- **Audio** — Footsteps + ambient driven by `PlayerFootsteps` and `Audio` scripts
- **Animation** — Mecanim + `NetworkAnimator` so animation triggers replicate across clients

## Project Layout

```
Assets/
├── Scenes/
│   ├── MainScene.unity           — gameplay scene
│   ├── MenuScene.unity           — main menu
│   └── MenuSceneLobbyVersion.unity
├── Scripts/
│   ├── Player/                   — PlayerMovement, PlayerCamera, PlayerInteractor, Controller (input)
│   ├── World/                    — Npc, InteractionPrompt + Bootstrap, SkyboxDriver, WorldClock
│   ├── Quests/                   — Quest (SO), QuestStatus, QuestManager
│   ├── Dialog/                   — DialogTree (SO), DialogController + Bootstrap
│   ├── Menu/                     — In-game menu, lobby, quest menu controllers + bootstraps
│   ├── Minimap/                  — minimap
│   └── Audio/                    — footsteps, music
├── Resources/                    — UXML/USS UI assets (auto-loaded at runtime)
├── Prefabs/Player/               — PlayerRemy, PlayerYBot, Main Camera
└── URP GanzSe Free Modular Character Pack/  — NPC art
```

## How to Add a New NPC + Quest

1. Right-click in Project → **Create → Quest**. Fill in `id`, `title`, `description`. Save under `Assets/Quests/`.
2. Right-click → **Create → Dialog Tree**. Build a tree of nodes/choices. One choice should have action `GiveQuest` pointing at the Quest you just made. Save under `Assets/Dialogs/`.
3. Drag a character model into the scene. Add Component → `Npc`. Set:
   - `Display Name`
   - `Interaction Radius` (default 2.5m is fine)
   - `Quest` → your new quest
   - `Dialog Before Quest` → your dialog tree
   - `Dialog During Quest` / `Dialog After Quest` → optional follow-up trees
4. Press Play, walk up, press E.

## Multiplayer Note

Quest state is currently **per-client local** — each player has their own quest log. Networking quest state is on the todo list; it'll be required before the betrayal mechanic and shared portal-completion can work.

NPCs themselves are static scene objects, so they exist for all players naturally without networking.
