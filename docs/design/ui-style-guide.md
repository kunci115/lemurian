# UI style guide (Lemurian)

Why this exists: the owner does not want generic, AI-looking menus (grids of grey boxes with default text). This guide fixes the rules the client UI is built and reviewed against. Sources: the owner's UI screenshots and the rules of the open-source game UI skill `threejs-game-ui-designer` (MIT, github.com/majidmanzarpour/threejs-game-skills), adapted to our Unity immediate-mode UI.

## 1. Identity (what makes it ours, not a template)
- Frame language: gilt bronze edges, lacquered dark panels, corner studs (exists: `Icons.Frame`). Add Nusantara ornament drawn procedurally into 9-slice textures: a **tumpal** (row of triangles) along panel headers, a **kawung** lattice faintly behind the bag grid, **sulur** vines in the corners. One motif per window family, never random decoration.
- Two palettes follow the people: Atlantean teal and gold, Garudhar ember and iron (the character screens already do this); in-game HUD stays neutral dark with the people's accent on bars and highlights.
- Type: replace Unity's default font with two open-licence (SIL OFL) faces: a display face with calligraphic character for titles, a clean humanist face for numbers and body. Never mix more than two. (Needs the owner's approval to download font files.)
- Icons: drawn, not letters. Today items use two-letter codes; the target is a procedural icon set (potion by tier and colour, armor silhouettes per slot and kingdom, weapon silhouettes per type, coin, bag) generated like the skill icons (`Icons.cs`). Until then the letter tiles are a stand-in, not the design.
- Motion: panels slide and fade in about 120 ms, buttons press with a 2 px travel and a click sound, bars ease, damage and heal numbers float. Nothing bounces or glows without a reason.

## 2. Information order (from the game UI skill)
Rank what is on screen: 1 survival and status (HP, FP, Energy, buffs), 2 the objective (quest tracker, markers), 3 feedback (hits, loot, notices), 4 flavour (story text). UI must never cover the player, a threat or the next decision: panels dock to the sides, the centre 40 percent of the screen stays free, notices fade.

## 3. Rules every window follows
- **Stable dimensions**: changing numbers never moves neighbours; text boxes are sized for the longest likely value (a 6-digit kepeng, a 5-digit HP, a long item name) and clip with an ellipsis, never overflow.
- **Every control has four states**: normal, hover, pressed, disabled (and keyboard focus). A disabled control says why on hover.
- **UI reads state, it never owns rules**: the server decides prices, cooldowns, space and ranges; the client only shows and sends intents (the macro sends `UseItem`, the server still enforces the 4 s cooldown).
- **Windows are movable, closable with Esc, and remember where they were**; layouts save per device; keys are rebindable; an Esc menu lists every panel.
- **Tooltips are standard**: name in quality colour, type line, stats with comparison against the worn item, description, price, action hint. Same layout everywhere.
- **Numbers read at a glance**: bars carry the value inside, colour-blind safe (colour plus pattern or icon for HP, FP, Energy), never red-green alone.
- **Scale**: virtual canvas 720 units tall, minimum text 11 units, hit areas at least 24 units.
- **Sound**: every click, open, close, buy, sell, level-up has a short cue.

## 4. Review checklist (run before calling a screen done)
1. Screenshot of each state: empty, normal, full, error, disabled. 2. Longest-value test for every text field. 3. Overlap test with the quest tracker, minimap, chat and the world at the extremes of the window size (1280x720 and 1920x1080). 4. Hover, pressed and disabled captured. 5. Keyboard path (open, move, act, close) works without the mouse. 6. No rule lives only in the client. Findings are written in the commit message.

## 5. Known gaps against this guide (to fix, in order)
Letter tiles for items; default font; panels not draggable; keys not rebindable; no hover/pressed art for most buttons; no sounds on UI clicks; the bag grid, trader and macro windows have no ornament yet; overlapping bag windows are cascaded, not draggable; trader rows clip long descriptions.

## 6. Third-party skills (decision pending)
Candidate Claude skills for UI work were found on GitHub (Anthropic's `frontend-design`, `impeccable`, `ui-ux-pro-max`, `taste-skill`, `hallmark`, and the game-specific `threejs-game-ui-designer`). They target the web or Three.js, not Unity. Nothing is installed: third-party skills are code and instructions that run with the agent's permissions. The useful rules of the game one are folded into this guide instead.
