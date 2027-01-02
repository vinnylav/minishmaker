# Minish Maker (custom fork)

This is a custom fork of [Minish Maker 0.6.1a](https://github.com/minishmaker/minishmaker), the level editor for The Legend of Zelda: The Minish Cap, made by the minishmaker team. We changed it to build our own hack. It isn't the official version, so please don't take problems with this fork to the original team.

**[Download the newest release](https://github.com/vinnylav/minishmaker/releases/latest)**: get `MinishMaker-World.zip`, unpack it anywhere and run `MinishMaker.exe` (Windows). You need your own ROM. No game data is included.

## What we changed

**World window**
- Arrange every room on one big board. Rooms that touch are connected.
- Make brand new rooms that the original game never had, up to 64 in each area
- Add the original overworld, or every cave, house and dungeon, from your ROM
- Draw entrances, teleports and beam rings between rooms
- Rough in roads, water, cliffs and ground across the whole board, then fill the rooms underneath
- Regions, a grid, a sketch of your own behind the board, and box or lasso select
- See the original warps, shrink spots, bombable walls and room contents
- Walk through the world: plays it from the start and lists what Link can't reach, what he would need for it, and where he can get stuck

**Drawing map**
- Brush sizes, paint bucket, select, copy, cut, paste, undo and redo
- Neighboring rooms show around the one you draw, to line up the edges
- Rough in works on the drawing map too, across the edge into the neighboring rooms
- Original map: flip to how the original game has the room, and select, copy or pick tiles from it
- Stamps: save a piece of a room under a name and place it in any room that has the same tiles. 90 ready-made ones come from your own ROM. A stamp editor changes them or starts new ones on a small map
- One line under the tool options says what the picked tool does now, and which keys go with it
- Auto brush: draw a path, water or cliffs, and the edges and corners follow. "Draw" lists what a room's tiles can draw, each with a small finished patch
- Auto brush, best guess: a tile that is no path, water or cliff (a hedge, a garden wall, a flower bed) draws more of the thing it is a part of, on both layers, with rims, corners and faces as the game's own rooms show them. "Draw" lists these too
- Teach the Auto brush your own edges from a patch that you drew by hand, hills included
- Floors and walls, in caves and rooms: draw floor and walls as kinds of land, and the tiles follow, with a ring around the brush that says how far tiles may change
- Out of doors, "Draw" lists all the ground, paths, water, high ground and trees that an area has, also in an empty room
- Ordinary caves: blocks, pots and bushes that lean on a wall are no longer copied as wall
- Paths that keep to the brush: "Inside brush" holds a path's or water's edge under the brush, and "Trail" draws the thinnest one
- Chest groups: a window that shows how many more chests, items and bombable walls the save can remember, with groups of your own to move rooms into
- Auto trees: pick a tree and draw a forest, on the drawing map or as a Forest stroke on the World board. Both kinds of tree in the woods, thick forest with its vines and light, and whole dead trees with one click
- Reanalyze: reads a whole room as a rough drawing and puts its edges right with the Auto brush as it is today, in one step that undo takes back. Trees with pieces missing and the floors and walls of caves are put right too. "Redo it all" in the same list picks every edge again. Each room says which auto tiles it was last reanalyzed with
- Combine the Mine's and Gleerok's tiles, so that both rooms can use both looks, or give the Crenel Bombs fountain the tiles of Deepwood Shrine
- Make a tile: draw a tile of your own or change one, pick what it does from a list in plain words, and use it in every room of the area. Changes from the Metatile Editor show up in Play too
- A brush that makes any wall climbable
- Zoom, and a tile panel you can move and resize
- Show collision: blocked tiles, water, holes and one-way ledges

**Placing things on the map**
- Chests, enemies, objects, items, entrances and bombable walls. Drag to move them.
- Characters and signs with your own words, switches, gates, hidden spots and fairies
- Sword teachers, figurines, minigames and 36 more enemies
- Signals that join things together, such as a switch that opens a gate. Chests, bombed walls and items that Link picks up can turn them on too
- Puzzle pieces: blocks, levers, torches, eye switches, clone tiles, minecarts and moving platforms, and rules that join their signals
- Shops with prices, and characters who sell or trade
- Your own quests, on the Quests page of the game's menu
- Items of your own: draw them, say what they do, and put them on the ground, in chests, shops, quests or with enemies
- Sprites: draw over the buttons, menu icons and other pictures of the game in its own colors, or save a sheet as a PNG, change it in another program and open it again. Link, the enemies and the characters are there frame by frame, with their movements playing as you draw. The title screen can be redrawn whole, with colors of your own. "Aseprite" opens a sheet there, keeps your layers, and takes the drawing back each time you save. "Original" puts a picture or a whole sheet back to how the original game has it
- Outfits for Link: clothes, hat and parachute in one, with their own colors and drawings. A cutscene, the start of the game or finding the hat puts them on, and at a wardrobe Link picks one himself. Six ready ones come with it
- Permanent numbers for every item spot and a "Never shuffle" tick, as groundwork for a later Randomize mode
- Cooking pots, with recipes that you make
- Phases: more than one drawing of the same room, switched by a signal
- Dungeons of your own: bosses, small and big keys, boss doors, maps and compasses
- Kinstones to hide, count and fuse, and fusions that open something anywhere in the world
- Wind crests and the ocarina, to fly around your own world map
- Day and night, with an ocarina that sets the time, lights that shine after dark, and a preview of any hour
- Drift stones, which Link stills with Stop, hits, and sends flying
- Chill, which freezes deep water into blocks of ice for Link to walk on
- The Magnet, which moves everything you tick as "Magnetable": metal slabs, blocks and chests, signs, torches, and whole pieces of your drawing such as a tree. It also pulls in enemies and pots, and shoots them out
- The Mirror, which makes a copy of Link that walks the other way round, with its own walls and holes. It strikes, shoots, presses floor buttons and pushes blocks
- Hot and cold rooms, where water, ice, lava and fire change how warm Link is, and food or clothes protect him
- Breath Seeds, which give Link more stamina
- Rain that makes the ground wet, walls slippery and puts out fires, snow that collects on the ground, thunderstorms, and heat waves
- Cutscenes, one that opens a new game included, and music and light for each room
- See what the original characters, objects and hidden events of a room do, with pictures and their scenes step by step

**Playing it**
- Play: opens your world in your emulator, in the room you are drawing or from the start, as a new Link or as God, who has every item. No other tools needed.
- Play needs a game to put your world in: a file named `play-base.bps`, next to `MinishMaker.exe`. That is a game of its own, so it isn't part of this repository or the download. Without it, everything but Play works.

**The app**
- A new look, dark or light, with World and Room as two tabs of one window. The original menus, buttons and editors are all still there.
- Automatic backups every few minutes, unsaved work included, and a list to go back to any of them
- Update app: saves your work, installs the newest version and reopens the same room
- Windows keep their size and place, and an update opens the ones you had open
- Stays open after most errors and writes a crash report

What you add in the World window, and most things you place, are saved in our own format (`World.txt`). They only appear in a game made with Play. The original Build button still builds drawn rooms and chests the normal way, without them.

[READ-ME-FIRST.txt](READ-ME-FIRST.txt) has the details.

## Credits and license

Minish Maker is by the [minishmaker team](https://github.com/minishmaker/minishmaker). Their [documentation](https://docs.minishmaker.com) covers the basics, which work the same here.

This fork has been changed since December 2026. Like the original, it is under the GNU GPL version 3 (see [LICENCE](LICENCE)).
