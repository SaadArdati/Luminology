# Luminology

Luminology is a deterministic, tick-based simulation written in C#. Godot 4.8 runs it as a
game, but the simulation itself does not use Godot. Only `Root.cs`, the node that moves the
clock, calls Godot. So you can run the simulation in a plain .NET console app, with no Godot
install.

The same seed always gives the same world on every machine. The simulation uses whole numbers
only, and runs 64 ticks for each second of sim time.

## Requirements

- The .NET SDK, version 10 or newer. The project targets `net10.0`.
- Godot 4.8, .NET edition, to run the game. The standard edition cannot run C#.

## Project layout

- `Core/` is the engine. It holds `World`, the tile map, ticks, events, beams and physics,
  and knows nothing about the game.
- `Climate/`, `Defense/`, `Movement/`, `Power/` and `Optics/` are game code. They hold the
  systems, world objects, mobs and materials.
- `Events/` holds the event types of the game.
- `Root.cs` and `root.tscn` are the Godot node and scene that run the world in real time.

## Build

Run this command in the repository folder.

```sh
dotnet build
```

The first build downloads the Godot .NET SDK package from NuGet. It does not need Godot.
Debug builds check integer math for overflow, so an overflow throws an exception instead of
giving a wrong number.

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
       <!-- Every source file except Root.cs, the only file that uses Godot. -->
       <Compile
         Include="$(Luminology)/**/*.cs"
         Exclude="$(Luminology)/Root.cs;$(Luminology)/.godot/**;$(Luminology)/addons/**" />
     </ItemGroup>
   </Project>
   ```

3. Create `Program.cs`. It makes the same starter world as `Root.cs`, and runs 30 seconds of
   sim time.

   ```csharp
   using System;
   using Luminology.Climate;
   using Luminology.Core;
   using Luminology.Core.Map;
   using Luminology.Defense;
   using Luminology.Events;
   using Luminology.Movement;
   using Luminology.Power;

   var world = new World { Seed = 1 };
   var me = new object();
   world.Listen<AnnouncementEvent>(me, e => Console.WriteLine($"tick {world.Tick}: {e.Text}"));

   // The same starter world as Root.cs.
   world.Add(new PowerGrid());
   world.Add(new Weather());
   world.Add(new Generator { Tile = new Tile(0, 0, 4), Output = Rate.PerSecond(1000) });
   world.Add(new SolarPanel { Tile = new Tile(0, 0, -4), PeakOutput = Rate.PerSecond(300) });
   world.Add(new LaserTower { Tile = new Tile(0, 0, 0) });
   world.Add(new PressurePlate { Tile = new Tile(-12, 0, 0) });
   world.Add(new Walker { Tile = new Tile(-30, 0, 0), Destination = new Tile(30, 0, 0) });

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
   tick 575: Click! Something stepped on the pressure plate at (-12, 0, 0).
   tick 831: A laser tower opened fire.
   tick 1247: A laser tower stopped firing.
   ```

The app compiles the files in your clone each time, so it always runs your latest changes.
Change the starter world or the number of steps to try other cases.

## Run with Godot

### In the editor

1. Open Godot 4.8 .NET. In the Project Manager, select **Import**, and pick `project.godot`
   in the repository folder.
2. In the FileSystem dock, open `root.tscn`.
3. Select **Run Current Scene**, or press F6 (Cmd+R on macOS). Godot builds the C# code first.

The project has no main scene yet. If you select **Run Project**, Godot asks you to pick one.
Pick `root.tscn`.

There are no visuals yet. The simulation prints its announcements to the Output panel.

### From the command line

Headless mode runs the game with no window. Run `dotnet build` first, because a headless run
loads the assembly that the build makes, and does not build the code itself.

```sh
dotnet build
godot --headless --path . --import
godot --headless --path . --fixed-fps 60 --quit-after 1800 res://root.tscn
```

- `--import` imports the project assets. Run it once after a fresh clone. Without it, Godot
  still runs the scene, but warns about an invalid UID in `root.tscn`.
- `--fixed-fps 60 --quit-after 1800` runs 1800 frames of exactly 1/60 second each, which is
  30 seconds of sim time. Then Godot quits.
- `res://root.tscn` names the scene to run, because the project has no main scene.

On macOS, the `godot` command is `/Applications/Godot_mono.app/Contents/MacOS/Godot`.

After the Godot banner, the output shows the same three announcements as the console app.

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
