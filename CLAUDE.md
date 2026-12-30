# MonoGame.Studies

This repo holds a series of studies building toward a full game engine on MonoGame; write code as future production-grade engine code.

- **Studies are examples, not templates.** Reuse their architecture and performance patterns by default; treat genre, visual style, controls, and game rules as one option among many. When applying a study to another game, start from that game's design, and don't copy the study's.
- **Player experience is the goal.** Explore what actually looks and feels good to the player in motion, informed by references from great games and VFX/art breakdowns. Metrics and precedent serve that goal; they don't replace it.
- **Engine-backed decisions.** Every technique needs precedent in a shipping engine (Unreal, Unity, Godot…) or a published talk/paper, cited in the feature's `DESIGN_*.md` (decisions, reasons and sources only: no capture images, metrics logs or reproduction steps); otherwise label it experimental and name the standard alternative. Prefer general, data-driven systems over special-case code, and keep engine systems free of game-specific types.
- **Built for performance.** No allocations in per-frame paths, O(1) per-entity work in data-oriented loops, batched GPU work, deterministic simulation (seeded RNG, fixed step). Measure before optimizing.
- **Verify by running it.** Check visual changes with MonoGame.AgentTools captures (the MCP `capture` tool): numbers plus images, including the gameplay camera and motion. Captures are for checking, never committed. Run subjective design choices past the user with A/B comparisons, and don't commit unless asked.
