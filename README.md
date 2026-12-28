# TINT · Paint mixing simulator

Walk up to a paint counter, pick a shade and follow the same can from the dispenser to the shaker. Switch to a camera under the lid to see the pigments fold together, then drag a piece of cardboard across the lid to leave a sample.

![TINT’s in-world color monitor, dispenser and shaker in a white studio](docs/screenshots/counter.png)

## Mix your first batch

1. Open this folder in **Unity 6000.5.5f1** with Windows Build Support. Open [Counter.unity](Assets/Counter.unity) and press **Play**. The room and machinery are built at runtime.
2. Press **E** or click the monitor. Choose **1 GAL** or **5 GAL**, then click a swatch to start. For a specific shade, open **Custom**, use the spectrum, RGB sliders or a six-digit hex value, and click **Mix this color**.
3. Leave the camera on Auto or press **7** during shaking for a close look inside. When the lid goes back on, drag across it to apply the swatch. Choose **New batch** to mix again.

| From the nozzle | Under the lid |
| --- | --- |
| ![A red tint stream pooling on the white base](docs/screenshots/nozzle.png) | ![Red and white paint curling together halfway through shaking](docs/screenshots/mixing.png) |
| **Dipping the card** | **Marking the lid** |
| ![A cardboard edge dipped into the mixed paint](docs/screenshots/dip.png) | ![A wet red streak on the lid behind the cardboard](docs/screenshots/swatch.png) |

All five images were captured in the TINT 3.2 Windows player.

## Controls

| Action | Input |
| --- | --- |
| Walk and look around | Click in the room, then use **WASD** and the mouse. **Esc** releases the pointer. |
| Open the dispenser or start a new batch | **E** |
| Choose a camera | **Tab** opens the list. **C** cycles through the eight views. |
| Select a view directly | **1–8** for live cameras, **0** for Auto, **F** for walking |
| Pause or resume the machine | **Space** |
| Mark or clean the finished lid | Drag in Auto or view **8**. **Backspace** clears the mark. |
| Mute sound or reset the scene | **M** toggles mute. **R** resets. |

## Build for Windows

For a 64-bit Windows player, select **Tools → TINT → Build Windows** in Unity. Run `Build/Windows/TINT.exe` and keep its neighboring files with it.

For a command-line build, close the Unity project and run either command from the project root in PowerShell.

```powershell
.\tools\build.ps1
.\tools\build.ps1 -Check
```

The first command builds the game. The second builds a separate check player and runs it in the background on Direct3D 11. The script uses Unity Hub’s default install location. For a different location, pass `-Unity` with the path to `Unity.exe`.

The [checks](Assets/TintCheck.cs) exercise the color picker, monitor, cameras, shaker, lid and swatch. They repeat each can size and compare frames for variation during mixing, stability while paused and agreement at the finish. Inspect captures, frame timings, pigment measurements and `pass.txt` in the newest folder under `Build/Results/`.

## How the paint moves

[PaintCounter](Assets/PaintCounter.cs) drives the dispenser and the shaker’s orbit. [WetPaint](Assets/WetPaint.cs) tracks the incoming stream, droplets and moving surface. [WetTransport](Assets/WetTransport.shader) carries pigment between two simulated layers on the GPU. Each batch starts with small changes to the deposits and shaker motion, so two runs of the same color can form different swirls. [WetCoating](Assets/WetCoating.shader) renders the result and brings it to the selected shade.

TINT is an independent visual simulation. It approximates fluid motion and color blending. The displayed doses and colors are unsuitable for formulating or matching real paint.
