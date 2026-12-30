# Stage unlock economy (playtest rebalance)

Source of truth in code: `StageEconomyPolicy`
(`unity_game/Assets/Afareet/Scripts/Progression/StageEconomyPolicy.cs`)
for rewards/bonuses/simulation, `StageRegistry` for the gates.
EditMode tests: `StageEconomyPolicyTests`.

## Why

Playtest video: stage 2 (Nile Corniche) showed **800 coins / 2 stars**
while a 4th-place race paid **60 coins / 0 stars** — 14 races of
grinding on the coin path and no progress at all on the star path.
That reads as a paywall in the first minutes of the game.

## Before / after

| Stage | Stars before → after | Coins before → after |
|---|---:|---:|
| Cairo Night | 0 → 0 | 0 → 0 |
| Nile Corniche | 2 → **1** | 800 → **400** |
| Downtown Cairo | 5 → **4** | 2000 → **1000** |
| Pyramids of Giza | 8 → **7** | 3500 → **2000** |
| Ring Road | 12 → **10** | 6000 → **3000** |

Position pay (coins / spirit / stars):

| Position | Before | After |
|---|---|---|
| 1st | 300 / 5 / 3 | **320** / 5 / 3 |
| 2nd | 200 / 3 / 2 | **240** / 3 / 2 |
| 3rd | 120 / 2 / 1 | **160** / 2 / 1 |
| 4th+ | 60 / 1 / 0 | **100** / 1 / 0 |

New progression bonuses (once per milestone, idempotent claim ids
`stagefirst:<id>:stars<n>` / `stagebest:<id>:stars<n>`):

- First finish on a stage: **+200 coins** (any position).
- Each new best star on a stage: **+40 coins**.

Unchanged helpers: career-node first-clear 250 + 100×node-index,
mode bonuses, daily event 250 + streak, cup completion 800/1200/2000.

## Races to unlock (simulation)

`StageEconomyPolicy.RacesToUnlock` counts **only** position pay +
stage bonuses, starting from an empty save, buying intermediate
stages when affordable. Career-node, mode, cup and daily money are
excluded, so real progression is faster than this table.

| Target | Always 1st | Always 2nd | Always 3rd | Always 4th |
|---|---:|---:|---:|---:|
| Nile Corniche | 1 | 1 | 1 | 2 |
| Downtown Cairo | 2 | 2 | 4 | 10 |
| Pyramids of Giza | 3 | 5 | 15 | 28 |
| Ring Road | 4 | 19* | 35* | 61* |

\* Star-best per stage caps at the finishing position's stars, so a
player who *never* improves a result stalls on the star path and
grinds coins in this pessimistic model. In the real game career-node
stars (one node settles per race) and cup/daily payouts shorten this
a lot; the table is a worst-case bound, not the expected path.

Design intent: stage 2 opens after one good race (1 star) or two
poor ones (coins); later stages stay aspirational for a session or
two; no stage can soft-lock behind the wallet because the star path
is always free.

## Existing saves

Every gate only moved **down** and purchased unlocks persist in
`StageCareerState`, so any stage open under the old gates stays open
— grandfathering is structural, no migration. Asserted in
`StageEconomyPolicyTests.ExistingSavesAreGrandfathered`. Existing
players also collect the new-best-star bonus on their next
improvement; nothing is clawed back.

## Display == grant

Results earnings shown to the player are the sum of every grant in
the settlement: career + race (`RaceSettlementSummary.CoinsGranted`)
+ stage bonus (`StageResultSummary.BonusCoinsGranted`) + mode/cup/
daily (`ModeResultSummary.BonusCoinsGranted`), wired in
`AfareetBootstrap.OnRaceResultsReady`.
