<p align="center">
  <img src="Assets/Art/UI/Logo_with_Name.png" alt="Secret Hidden in Fallen Temple" width="320">
</p>

# Secret Hidden in Fallen Temple (SHIFT)

A 3D exploration game made for GitHub Game Off 2026 by Chathura Jayalath (design and programming) and Anjalee Srimaalee (art, UI and HUD).

> Parts marked **[Post-jam]** were added after our Game Off 2026 submission on 1 December 2026. They are in this repository but not in the jam build on itch.io. See [What's new since the jam](#whats-new-since-the-jam).

Find the Secret hidden in a fallen temple. You play one mind with three personalities, and after every fifth counted action you shift to another of them. Each one sees the forest differently and can do things the others cannot:

- **Reaver** sees the least. Hunts animals, cooks squirrels and sharpens his blade on stones.
- **Shade** sees far but fears everything: lingering near trees hurts him, and squirrels turn on him. Pilgrims and monks calm him.
- **Thinker** is slower and sees far. Picks fruit from trees, catches squirrels and climbs large stones.

The third action of each cycle shows who comes next. Offer flowers at the glowing shrines to wake the next shrine in each chain, trade fruit for clue points, spend them on Track to find the way, and reach the Secret.

Two bonus shrines give a lasting boost to speed or vision, and a monk's bonus clue shows the way to each. The Secret earns one star and each bonus shrine one more, up to three.

## Three ways to play **[Post-jam]**

- **Tutorial**: level 1 with tips, a short list of objectives and a golden trail to your next step. It always uses the same map and starts as Thinker.
- **Beginner**: levels 1 to 3.
- **Expert**: levels 3 to 5.

Levels grow from 100 m to 400 m across, with more shrine chains, lions and gardens. The jam build has levels 1 to 3 (100 to 300 m); levels 4 and 5 (350 and 400 m) are **[Post-jam]**. Finding the Secret grants the Blessing of the Secret **[Post-jam]**: you move faster and see farther in the next level, and blessings stack within a run.

## A new world every run

Every map is built while the game loads, from a seed, by our own world generator:

- **Layout**: Recursive Division splits the map into rooms joined by openings. Each wall becomes cliffs, ravines with water, dense woodland, fallen trees or temple ruins. Larger levels raise rooms onto terraces joined by ramps.
- **Regions**: sanctuaries around the shrines, lion lairs, flower gardens guarded by lions, hidden gardens in dead ends, and open woodland with trees, stones, bushes and fruit.
- **Shrines by walking distance**: the first shrine of each chain lies near the start and the last beside the Secret, which hides in a hard-to-reach dead end. The chains are linked to keep the total walk short.
- **Ground** **[Post-jam]**: the floor changes colour with the walls nearby and with height, so ravines, corrupted woods and rocky ridges read at a glance.

## A living forest

The creatures follow their own rules, and you can watch them and use them:

- **Lions hunt squirrels.** A lion busy with a hunt or a meal ignores you, and after eating it rests before hunting again.
- **Squirrels live in groups.** When one sees a lion the whole group runs. Lost squirrels are replaced out of your sight, so the forest never empties.
- **Monks bless lions.** A monk calms a restless lion nearby: the lion bows and walks away peacefully for a while. Staying near a monk is a good place to be. The golden glow and sound of the blessing are **[Post-jam]**.
- **Pilgrims wander** between shrines and scenic spots, wave at you, trade clue points for fruit, and run from lions and from a swinging weapon. Trading again after a while, and giving more clue points per trade, are **[Post-jam]**.
- **Use what you see.** Thinker can catch a squirrel and feed it to a lion to keep it busy. Reaver can hunt squirrels and cook them. Any personality can hide in a bush, but not while a lion is already watching.
- **Fear is real.** Shade takes damage lingering near trees, and squirrels turn hostile around him. Pilgrims and monks calm him.

## What's new since the jam

Added after the submission on 1 December 2026, not in the jam build:

- Three runs on the Title: Tutorial, Beginner and Expert.
- A guided tutorial: tips, current and next objective, and a trail of light to a target away from lions.
- Levels 4 and 5, and the Blessing of the Secret between levels.
- More clue points: pilgrims give 1 to 8 (3 on average) and trade again later; a monk whose bonus clue cannot help gives clue points instead; fruit trees regrow.
- Ground colours that blend by the nearby walls and by height.
- Monks and pilgrims play gift animations and give way to each other; monk blessings glow and chime.
- Banners and sounds when a shrine wakes, a bonus shrine is used or the Secret appears; hints at shrines that need more flowers or are still asleep.
- Floating, spinning pickups.

## Play

- itch.io: https://deamonpog.itch.io/secret-hidden-in-fallen-temple
- The itch.io build is our Game Off 2026 submission (1 December 2026). The **[Post-jam]** work in this repository will follow as a post-jam release.
- Windows (64-bit) and macOS (Apple Silicon only).
- macOS: the app is not signed. On macOS 15 or later, try to open it once, then go to System Settings > Privacy & Security and choose Open Anyway. If macOS says the app is damaged, run `xattr -cr "/path/to/Secret Hidden in Fallen Temple.app"` in Terminal.

## Controls

| Action | Key |
|---|---|
| Move | W A S D or arrow keys |
| Skills of the current personality | Left and right mouse buttons |
| Interact | E |
| Eat or use items | 1, 2, 3 |
| Track (spends a clue point, bonus clues are kept) | Left Shift |
| Turn the camera | Mouse, or hold the middle mouse button (choose in Settings) |
| Zoom | Mouse wheel |
| Pause | Esc |
| Fullscreen or window | Alt+Enter (Windows) |

## Opening the project

1. Use Unity 6000.3.29f1 (Unity 6.3 LTS). The project uses the Universal Render Pipeline and the Input System; packages restore from `Packages/manifest.json`.
2. `Assets/ThirdParty` is not in this repository, because several pack licences do not allow redistribution. Get each pack from the link in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and place it in the folder listed there. Sounds go in `Assets/ThirdParty/Sounds`, the original font files in `Assets/ThirdParty/Fonts`.
3. Open `Assets/Scenes/Game.unity` and press Play.

Prefabs and the scene refer to pack files by the GUIDs of our copies. A pack imported from its original Unity package usually keeps them; a pack downloaded as loose model or sound files will need its references set again.

## Project layout

- `Assets/Scripts/Core`, `Player`, `World`, `UI`, `Audio`: the game code. `World/WorldGenerator.cs` and `World/MapPlan.cs` build the maps.
- `Assets/Scenes/Game.unity`: the game scene. The level is generated at runtime.
- `Assets/Rendering/Ground`: the ground Shader Graphs and materials **[Post-jam]**.
- `Assets/Data/Credits.txt`: the text of the in-game Credits screen.
- `Docs/interactions.md`: what each personality can do with each thing in the world.

The editor and development builds have test cheats on F1 to F12 (F1 shows the list). Release builds have none.

## How this was made

All art, UI and HUD graphics were drawn by Anjalee Srimaalee. Chathura Jayalath designed and programmed the game in Unity. During development he used AI assistants to help plan the architecture and its design diagrams, to research free sounds and check asset licences, and to help write documents such as this README. Up to the jam submission, AI drafted code that he reviewed, revised and typed in himself; after the jam, AI also wrote code directly into the project, which he reviewed line by line in version control and tested before every check-in. Models, sounds and fonts are third-party assets, listed in THIRD_PARTY_NOTICES.md.

## Credits

See the Credits screen in the game and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## License

Copyright © 2026 Chathura Jayalath and Anjalee Srimaalee. All rights reserved.

SHIFT: Secret Hidden In Fallen Temple is an independently developed proprietary game with publicly available source code. This project is not open source.

The source code is published for educational reference, evaluation, and participation in GitHub Game Off 2026.

See [LICENSE.md](LICENSE.md) for permitted uses and restrictions.

Third-party materials are governed by their respective licenses. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for additional information.