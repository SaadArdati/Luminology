# Luminology

Luminology is a deterministic, tick-based simulation written in C#. Godot 4.8 runs it as a
game, but the simulation itself does not use Godot. Only `Root.cs`, the node that moves the
clock, and `View/`, which draws the world, call Godot. So you can run the simulation in a
plain .NET console app, with no Godot install.

The same seed always gives the same world on every machine. The simulation uses whole numbers
only, and runs 64 ticks for each second of sim time.

## Requirements

- The .NET SDK, version 10 or newer. The project targets `net10.0`.
- Godot 4.8, .NET edition, to run the game. The standard edition cannot run C#.

## Project layout

- `Core/` is the engine. It holds `World`, the tile map, ticks, events, beams and physics,
  and knows nothing about the game. `Core/Things/` holds the three kinds of thing. A system
  has no place, a world object stays on one tile, and a mob moves freely.
- `Game/` is game code. It holds the systems, world objects, mobs, materials and events.
- `View/` draws the world in Godot. It only reads the simulation.
- `View/Models/` holds only the 3D models, as `.glb` files. `Tools/build_models.py` is the
  Blender script that makes them, so change the script and run it again to change a model.

  ```sh
  blender --background --factory-startup --python Tools/build_models.py
  ```

- `Root.cs` and `root.tscn` are the Godot node and scene that run the world in real time.

## Build

Run this command in the repository folder.

```sh
dotnet build
```

The first build downloads the Godot .NET SDK package from NuGet. It does not need Godot.
Debug builds check integer math for overflow, so an overflow throws an exception instead of
giving a wrong number. They are also optimized, because the editor runs Debug builds. 100,000
mobs need about 14 ms per tick without optimization, and about 2 ms with it.

## Run without Godot

A console app can compile the simulation sources and step the world as fast as the CPU
allows. Use it to try out changes, and to check that the results stay the same.

1. Make a folder outside the repository. The Godot project compiles every `.cs` file under
   its own folder, so a console app inside the repository breaks the Godot build.

   ```sh
   mkdir ~/luminology-sandbox
   cd ~/luminology-sandbox
   ```

2. Create `Sandbox.csproj`. Set `Luminology` to the folder of your clone.

   ```xml
   <Project Sdk="Microsoft.NET.Sdk">
     <PropertyGroup>
       <OutputType>Exe</OutputType>
       <TargetFramework>net10.0</TargetFramework>
       <Nullable>enable</Nullable>
       <CheckForOverflowUnderflow>true</CheckForOverflowUnderflow>
       <!-- Lets a newer .NET runtime run it when .NET 10 is not installed. -->
       <RollForward>Major</RollForward>
       <!-- The folder of your clone of the repository. -->
       <Luminology>/path/to/luminology</Luminology>
     </PropertyGroup>
     <ItemGroup>
       <!-- Every source file except the ones that use Godot, Root.cs and View/. -->
       <Compile
         Include="$(Luminology)/**/*.cs"
         Exclude="$(Luminology)/Root.cs;$(Luminology)/View/**;$(Luminology)/.godot/**;$(Luminology)/addons/**" />
     </ItemGroup>
   </Project>
   ```

3. Create `Program.cs`. It makes the same starter world as `Root.cs` without the horde, and
   runs 30 seconds of sim time.

   ```csharp
   using System;
   using Luminology.Core;
   using Luminology.Core.Map;
   using Luminology.Game.Climate;
   using Luminology.Game.Defense;
   using Luminology.Game.Events;
   using Luminology.Game.Movement;
   using Luminology.Game.Power;

   var world = new World { Seed = 1 };
   var me = new object();
   world.Listen<AnnouncementEvent>(me, e => Console.WriteLine($"tick {world.Tick}: {e.Text}"));
   world.Listen<LaserFiredEvent>(me, e => Console.WriteLine(
       $"tick {world.Tick}: beam stopped by {e.Beam.StoppedBy?.GetType().Name ?? "nothing"}"));

   // The same starter world as Root.cs, without the horde.
   world.Add(new PowerGrid());
   world.Add(new Weather());
   world.Add(new Generator { Tile = new Tile(0, 0, 4), Output = Rate.PerSecond(1000) });
   world.Add(new SolarPanel { Tile = new Tile(0, 0, -4), PeakOutput = Rate.PerSecond(300) });
   world.Add(new LaserTower { Tile = new Tile(0, 0, 0) });
   world.Add(new PressurePlate { Tile = new Tile(-12, 0, 0) });
   world.Add(new Walker
   {
       Position = Point.FloorCenterOf(new Tile(-30, 0, 0)),
       Destination = Point.FloorCenterOf(new Tile(30, 0, 0)),
   });

   // 30 seconds of sim time, as fast as the CPU allows.
   for (var i = 0; i < 30 * World.TicksPerSecond; i++)
   {
       world.Step();
   }
   ```

4. Run the app.

   ```sh
   dotnet run
   ```

   The output is the same on every run.

   ```text
   tick 559: Click! Something stepped on the pressure plate at (-12, 0, 0).
   tick 815: A laser tower opened fire.
   tick 815: beam stopped by Walker
   tick 943: beam stopped by Walker
   tick 1071: beam stopped by Walker
   tick 1199: beam stopped by Walker
   ...
   tick 1839: beam stopped by Walker
   ```

   The walker walks into the tower, because it has no way around it. It gives up beside the
   tower, and the tower fires at it every 2 seconds until the run ends.

The app compiles the files in your clone each time, so it always runs your latest changes.
Change the starter world or the number of steps to try other cases. To test a big crowd, add
this line.

```csharp
world.Add(new Horde { Count = 100_000, Center = new Tile(156, 0, 0), Radius = 160 });
```

## Run with Godot

### In the editor

1. Open Godot 4.8 .NET. In the Project Manager, select **Import**, and pick `project.godot`
   in the repository folder.
2. Select **Run Project**, or press F5 (Cmd+B on macOS). Godot builds the C# code first, then
   runs `root.tscn`, the main scene.

The game can open in a separate window. To play it in the **Game** tab of the editor, open
**Editor Settings** and find **Run > Window Placement > Game Embed Mode**. Pick **Embed
Game**. That is a setting of your editor, not of the project.

The view draws each kind of thing from the simulation, standing exactly where the simulation
puts it. The floor has a grid, so you can see mobs stand between tiles. Mobs collide with
buildings and push apart in crowds, and they move smoothly between ticks. The tower draws each
shot as a beam. A horde of 100,000 walkers wanders east of the tower. Change **Horde Size** on
the root node in the Inspector to try another number, or 0 to turn it off. The text at the top
left shows the frame rate and the time the simulation takes each frame.

The camera and controls work like a classic isometric real-time strategy game.

| Input | Action |
|---|---|
| Two-finger swipe on a trackpad, WASD, the arrow keys, or the mouse at the window edge | Scroll the map |
| Pinch on a trackpad, or the mouse wheel | Zoom toward the mouse |
| Middle mouse drag | Pan |
| Left click, or left drag for a box | Pick mobs. Hold Shift to add to the pick. |
| Right click on the floor | Send the picked walkers there, in a square, around walls |
| A button on the build bar, or a number key | Start to place that building |
| Click on the map, or drag from the button and let go | Place it. Hold Shift to place more. |
| Hold the button down on the map and move the mouse around the tile | Turn the building to face the mouse. Let go to place it. |
| R while you place | Turn the building a quarter |
| Right click or Escape while you place | Stop placing |
| Left click on a building | Pick it, and show its panel |
| Delete, Backspace, or **Remove** on the panel | Remove the picked building |

Each kind of building decides how it turns. A reflector turns freely, so it can aim a beam at
any angle. Most buildings turn by quarters. A wall and a pressure plate do not turn. The panel
of a building that turns shows its facing.

A laser tower needs 500 W. The starter generator makes 1000 W, so build more generators for
more towers. The panel of a tower says when it has no power.

The simulation prints its announcements to the Output panel.

Godot makes a `.uid` file next to each script and shader it sees, so a scene can find a file
after a rename. Commit them. `Core/` and `Game/` hold a `.gdignore` file, so Godot does not
look inside them. They hold only plain simulation code, which never needs a `.uid` file.

### From the command line

Headless mode runs the game with no window. Run `dotnet build` first, because a headless run
loads the assembly that the build makes, and does not build the code itself.

```sh
dotnet build
godot --headless --path . --import
godot --headless --path . --fixed-fps 60 --quit-after 1800
```

- `--import` imports the project assets. Run it once after a fresh clone. Without it, Godot
  still runs the scene, but warns about an invalid UID in `root.tscn`.
- `--fixed-fps 60 --quit-after 1800` runs 1800 frames of exactly 1/60 second each, which is
  30 seconds of sim time. Then Godot quits.

On macOS, the `godot` command is `/Applications/Godot_mono.app/Contents/MacOS/Godot`.

After the Godot banner, the output starts with the plate click. Then the tower opens and
stops fire again and again, as walkers from the horde come into its range and leave it.

```text
Click! Something stepped on the pressure plate at (-12, 0, 0).
A laser tower opened fire.
A laser tower stopped firing.
```

If Godot prints `Cannot instantiate C# script because the associated class could not be
found`, the assembly is missing. Run `dotnet build`, then run the scene again.

## Tests

There is no automated test suite yet. Use the console app to check the simulation, and the
headless run to check the Godot side.
