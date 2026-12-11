# Rubberband Racing

Unity 6.4 (6000.4.5f1) URP project. Multiplayer (2–8, PC) racing game where a thrown rubber band's shape becomes an F1-style track.

**The full design and milestone plan is in `Docs/DevelopmentPlan.md` — read it before starting work.** Work milestone by milestone (M0 → M6; later ideas are listed as possible future ideas) and keep that file updated when decisions change.

Conventions:
- Game code goes under `Assets/_Game/` (see the plan for the folder layout).
- Track generation code stays pure (no MonoBehaviour dependencies) so it can be EditMode-tested.

Verifying work (the Editor is usually open with the Pipeline package):
- Compile: `unity recompile --format json`. Tests: `unity command test run --mode editor` (`unity test` refuses a project that is open).
- Drive the live Editor with `unity command script eval --file <x.cs>`; Play mode via `unity command editor.playmode start|stop`; screenshots via `unity command capture game_view --output-path <png>`.
- TrackLab time trial + `TimeTrial.Autopilot` (P) is the quick way to check driving/track changes end to end.
- `Tools/divecheck.sh` plays a bot round and records the band → car dive frame by frame (report + contact sheets in `Logs/DiveCheck/latest/`, pops flagged). Run it after any change to what the dive shows; see "Dive check" in the plan's section 14.
- `Tools/perfcheck.sh` measures every graphics preset at the worst shot (8 cars on the grid, 1080p) plus what each part costs (`Logs/PerfCheck/latest/`); a built player takes `-rbr-perfcheck`. `HitchWatch.Start/Stop` (Editor) logs the heaviest samples of every long frame. See M6l in the plan's section 14.
- Graphics presets live in `Look/GraphicsQuality.cs`; after changing the table run *Rubberband Racing ▸ Build quality presets*.
