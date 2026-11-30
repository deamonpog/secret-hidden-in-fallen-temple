# Secret Hidden in Fallen Temple (SHIFT)

A 3D exploration game made for GitHub Game Off 2026 by Chathura Jayalath (design and programming) and Anjalee Srimaalee (art, UI and HUD).

Find the Secret hidden in a fallen temple. You play one mind with three personalities, and after every fifth counted action you shift to another of them. Each one sees the forest differently and can do things the others cannot:

- **Reaver** sees the least. Hunts animals, cooks squirrels and sharpens his blade on stones.
- **Shade** sees far but fears trees and squirrels. Stays calm near pilgrims and monks.
- **Thinker** is slower and sees far. Picks fruit from trees, catches squirrels and climbs large stones.

The third action of each cycle shows who comes next. Offer flowers at the glowing shrines, spend clue points on Track to find the way, and reach the Secret. Every run builds a new forest from a new seed.

Two bonus shrines give a lasting boost to speed or vision, and a monk's bonus clue shows the way to each. The Secret earns one star and each bonus shrine one more, up to three.

## Play

- itch.io: https://deamonpog.itch.io/secret-hidden-in-fallen-temple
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

- `Assets/Scripts/Core`, `Player`, `World`, `UI`, `Audio`: the game code.
- `Assets/Scenes/Game.unity`: the game scene. The level is generated at runtime.
- `Assets/Data/Credits.txt`: the text of the in-game Credits screen.
- `Docs/interactions.md`: what each personality can do with each thing in the world.

The editor and development builds have test cheats on F1 to F12 (F1 shows the list). Release builds have none.

## How this was made

All art, UI and HUD graphics were drawn by Anjalee Srimaalee. Chathura Jayalath designed and programmed the game in Unity. During development he used AI assistants to help plan the architecture and its design diagrams, to draft code that he reviewed, revised and typed in himself, to research free sounds and check asset licences, and to help write documents such as this README. Models, sounds and fonts are third-party assets, listed in THIRD_PARTY_NOTICES.md.

## Credits

See the Credits screen in the game and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## License

Copyright © 2026 Chathura Jayalath and Anjalee Srimaalee. All rights reserved.

SHIFT: Secret Hidden In Fallen Temple is an independently developed proprietary game with publicly available source code. This project is not open source.

The source code is published for educational reference, evaluation, and participation in GitHub Game Off 2026.

See [LICENSE.md](LICENSE.md) for permitted uses and restrictions.

Third-party materials are governed by their respective licenses. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for additional information.