# Character flow (owner brief, Nov 1)

Reference patterns: the wizard flow of [Daggerfall Unity](https://github.com/Interkarma/daggerfall-unity/blob/13df131d6d3365212b263fd018ed8c24a226b54b/Assets/Scripts/Game/UserInterfaceWindows/DaggerfallStartNewGameWizard.cs) (one step per screen, back at every step), and the per-race data plus colour tables of the [UMA add-on for MMORPG KIT](https://github.com/suriyun-mmorpg/UnityMultiplayerARPG_UMA). Look inspiration: a live 3D preview while you pick, like VRoid.

## Screens, one at a time
1. **Title / account**: sign in, register, or continue as a guest (device token).
2. **Choose your people**: four panels per the world bible (Lemurian, Atlantean, Garudhar, Nagari); the slice builds Atlantean and Garudhar, the other two show "Coming soon" with their lore. Hero showcase on the stage (Atlantean, Garudhar): two big panels with the 3D hero standing on a stage, lore blurb, colours.
3. **Character check**: the client asks the server whether a character exists for this account/token.
   - Exists: a character card (portrait stage, class, level, zone) with **Enter**; a smaller "Make a new character" is not offered yet (one character per account for now).
   - None: go to the creator.
4. **Creator** (3D preview in the middle, rotatable): steps with Back/Next: **Job** (3 per people) -> **Body** (gender, height, build) -> **Face and hair** (skin tone, eye colour, hair colour) -> **Review** (everything chosen, **Create**).
5. **Story intro**: 3-4 short pages per people, text over a dark panel; **Continue** or **Skip**.
6. **Enter the world** at level 1 at the people's starting place, wearing the Lv 1-5 starter kit.

## Data
- Appearance = 6 bytes: gender, skin tone, hair colour, eye colour, height, build. Sent in `Hello`, saved with the character, broadcast in `PlayerState.app` so everyone sees the same look.
- New persisted characters get the starter kit (first-set armor of their people and the job's weapon, plus a shield for knife jobs).
- Check endpoint: `POST /api/character {token}` -> `{exists, class, level, app}`.

## Customisation (today)
Runtime changes on the VRM: skin tone (tint), hair and eye colours (greyscale texture times the chosen colour), height (uniform scale) and build (width scale). Needs VRoid models per gender and people: male exist; female models are made next. Hair styles beyond the model's own need more VRM variants.
