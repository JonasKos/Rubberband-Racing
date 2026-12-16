<h1 align="center">
  <img src="Docs/media/rubberband-racing.svg" width="100%" alt="Rubberband Racing">
</h1>

<p align="center">
  <strong>Throw a rubber band across the bedroom floor. Race the shape it lands in.</strong><br>
  Windows · Up to 8 drivers · Online, LAN &amp; bots
</p>

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="Docs/media/grid.jpg">
    <img src="Docs/media/rug-to-grid.gif" width="100%" alt="Eight cars launch from the grid. The loop returns to the bedroom, where the camera dives into the winning rubber band as the rug turns into a circuit.">
  </picture>
</p>

<p align="center">
  <a href="#start-a-race">Start a race</a> &nbsp;·&nbsp;
  <a href="#controls">Controls</a> &nbsp;·&nbsp;
  <a href="#under-the-hood">Under the hood</a>
</p>

## Three tugs to fix that hairpin

Everyone throws at once. Curve your flick to put spin on the band, then use up to **three tugs** to reshape it. Pull a corner wide for a fast sweeper, or fold the band over itself and see who votes for it.

<p align="center">
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="Docs/media/playmat.jpg">
    <img src="Docs/media/throw.gif" width="49%" alt="A red band tumbles onto the rug, settles and stretches into a new shape with a tug.">
  </picture>
  <picture>
    <source media="(prefers-reduced-motion: reduce)" srcset="Docs/media/underpass.jpg">
    <img src="Docs/media/first-corner.gif" width="49%" alt="Car number seven chases the pack under a bridge and brakes for a left-hander with a green car close behind.">
  </picture>
</p>

The lobby votes on the bands. The winner places the start line **right on the rubber**, and the camera dives into that spot. By the time the lights go out, everyone has seen the layout. Nobody has driven a lap.

## Which one would you vote for?

Count the crossings before the camera dives. Each clip ends with the circuit from above, lined up with the original throw. The band with the most twists gave us the longest straight.

<table>
  <tr>
    <td align="center" width="50%">
      <a href="Docs/media/dive-loop.gif">
        <picture>
          <source media="(prefers-reduced-motion: reduce)" srcset="Docs/media/dive-loop.jpg">
          <img src="Docs/media/dive-loop.gif" width="100%" alt="A cyan band with a hook at the bottom becomes a circuit around a lake, with no crossings.">
        </picture>
      </a><br>
      <strong>No bridges</strong> · 564&nbsp;m&nbsp;straight
    </td>
    <td align="center" width="50%">
      <a href="Docs/media/dive-one-bridge.gif">
        <picture>
          <source media="(prefers-reduced-motion: reduce)" srcset="Docs/media/dive-one-bridge.jpg">
          <img src="Docs/media/dive-one-bridge.gif" width="100%" alt="The small loop at the top of the purple band becomes a single overpass above a sweeping bend.">
        </picture>
      </a><br>
      <strong>One bridge</strong> · 336&nbsp;m&nbsp;straight
    </td>
  </tr>
  <tr>
    <td align="center" width="50%">
      <a href="Docs/media/dive-two-bridges.gif">
        <picture>
          <source media="(prefers-reduced-motion: reduce)" srcset="Docs/media/dive-two-bridges.jpg">
          <img src="Docs/media/dive-two-bridges.gif" width="100%" alt="A yellow band crosses at both ends, forming two bridges on a long diagonal circuit.">
        </picture>
      </a><br>
      <strong>Two bridges</strong> · 504&nbsp;m&nbsp;straight
    </td>
    <td align="center" width="50%">
      <a href="Docs/media/dive-three-bridges.gif">
        <picture>
          <source media="(prefers-reduced-motion: reduce)" srcset="Docs/media/dive-three-bridges.jpg">
          <img src="Docs/media/dive-three-bridges.gif" width="100%" alt="A long yellow band with three twists becomes a circuit with three bridges, one just above the grid.">
        </picture>
      </a><br>
      <strong>Three bridges</strong> · 772&nbsp;m&nbsp;straight
    </td>
  </tr>
</table>

## One throw, three views

<p align="center">
  <a href="Docs/media/band.jpg"><img src="Docs/media/band.jpg" width="32%" alt="A yellow rubber band crosses itself once, with a small kink at the lower left."></a>
  <a href="Docs/media/circuit.jpg"><img src="Docs/media/circuit.jpg" width="32%" alt="Overhead view of the resulting circuit, with the same crossing and kink between the trees."></a>
  <a href="Docs/media/bridge.jpg"><img src="Docs/media/bridge.jpg" width="32%" alt="A closer view of the bridge carrying one stretch of the circuit over the other."></a>
</p>

Look for the little kink at the bottom left of the yellow band. You can still see it in the road between the trees. The twist in the middle becomes a bridge. That one throw gave us a **4 km lap** with a **720 m straight**.

## Start a race

To run from source, install Unity [6000.4.5f1](ProjectSettings/ProjectVersion.txt) and Git LFS, then clone the project with its assets.

```sh
git lfs install
git clone https://github.com/JonasKos/Rubberband-Racing.git
cd Rubberband-Racing
git lfs pull
```

1. Add the cloned folder in Unity Hub and open the project.
2. Open [Boot.unity](Assets/_Game/Scenes/Boot.unity) and press **Play**. You can practise throwing on the rug while the menu is open.
3. To race solo, choose **Host LAN** and add opponents with **+ Bot**. Use **Laps** to pick the race length, then select **Start round**.

**Playing with friends?** Choose **Host online** and share the join code. Friends enter it under **Join code** and select **Join**. On the same network, choose **Host LAN** instead. Friends enter your local IP address and select **Join LAN**.

## Controls

| Action | Mouse and keyboard | Gamepad |
| --- | --- | --- |
| Throw | Hold left click, swing forward and release | Pull the right stick back, then flick forward |
| Tug | Click and drag the band | Move the hand with the left stick and hold **A** to drag |
| Zoom / pan | Scroll / drag with the middle button | **LB** or **RB** / right stick |
| Set the start line | Point at the band and click | Slide along the band with the left stick and press **A** |
| Drive | **WASD** or arrow keys | Left stick to steer, **RT** to accelerate, **LT** to brake |
| Reset to track | **R** | **Y** |
| Spectate / return | **Tab** / **Esc** | **LB** or **RB** / **B** |

## Under the hood

<p align="center">
  <img src="Docs/media/number-seven.jpg" width="49%" alt="Red number seven on the starting straight in front of the grandstand.">
  <img src="Docs/media/grandstand.jpg" width="49%" alt="The start straight from above, with the Ferris wheel, hot air balloons and mountains beyond.">
</p>

- [Band simulation](Assets/_Game/Scripts/Band/BandSimulation.cs) models a loop of connected points with stretch, bending, friction and self-collision.
- [Track generation](Assets/_Game/Scripts/Track/TrackGenerator.cs) turns those points into a closed spline, makes room for tight corners and builds bridges at crossings. Each client generates the same circuit from the winning shape.
- [The camera dive](Assets/_Game/Scripts/Camera/ScaleSwapTransition.cs) follows one path at two scales. It tracks the chosen start point as the rug gives way to grass and the road rises into hills.
- [Graphics settings](Assets/_Game/Scripts/Look/GraphicsOptions.cs) include NVIDIA DLSS and DLAA on supported hardware. Full ray tracing adds car paint reflections, soft sun shadows and a bounce of indirect light.

The GIFs show eight-car bot races captured on Windows with Unity 6000.4.12f1. If Full ray tracing crashes at the grid on 6000.4.5f1, switch it off or try 6000.4.12f1 in a separate project copy.

[Development plan](Docs/DevelopmentPlan.md) · [Tests](Assets/_Game/Tests/EditMode) · [Asset credits](Docs/AssetCredits.md)
