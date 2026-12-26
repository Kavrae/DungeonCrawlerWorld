# Ability scores

## Stats / AbilityScores infra

`Game/Modules/AbilityScores/`: `AbilityScoreComponent` (1-300, precomputed `Total`) for 5 Core
(Str/Int/Con/Dex/Cha) + 2 Hidden (Luck/Wisdom, never shown/level-up). Grant modifiers via
`AbilityScoreEffects.GrantModifier`, not raw `StatModifierEffects.Apply` -- keeps `Total` in sync
(precomputed eagerly, unlike other stats). Player rolls 2-10 (cluster 3-7); every other race flat 5
(placeholder). Consumer wiring still open (see TODO.md).

## Ability Score window

`AbilityScoreWindow` (`Presentation/UI/AbilityScores/`) exists alongside Inventory (same
Folder+pooled-Window pattern). Displays the 5 Core scores' `Total` + a buff/debuff origin popup
filtered from `MultiComponentPool<StatModifierComponent>`. Stat-point assignment on level-up blocked on
level-up existing.
