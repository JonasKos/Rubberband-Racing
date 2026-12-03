# Rubberband Racing

Unity 6.4 (6000.4.5f1) URP project. Multiplayer (2–8, PC) racing game where a thrown rubber band's shape becomes an F1-style track.

**The full design and milestone plan is in `Docs/DevelopmentPlan.md` — read it before starting work.** Work milestone by milestone (M0 → M7) and keep that file updated when decisions change.

Conventions:
- Game code goes under `Assets/_Game/` (see the plan for the folder layout).
- Track generation code stays pure (no MonoBehaviour dependencies) so it can be EditMode-tested.
