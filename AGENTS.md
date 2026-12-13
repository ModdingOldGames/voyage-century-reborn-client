# AGENTS.md — direction for anyone (human or AI) working on OpenVCO

## Game direction: the journey is the point

OpenVCO recreates Voyage Century Online as it played around **2007–2009** (English client 0.70, IGG).
It is meant to be a **slow game**. Levelling a skill, saving up for a ship, sailing a long trade route,
grinding crabs on the Athens beach with a bare fist — that early and middle game *is* the game.

Later versions of VCO/BBO went the other way: boosted experience rates, powerful early-game gear
(for example a starter-level weapon with 25+ attack and extra damage bonuses), shortcuts and cash-shop
items that let players skip straight to the end game. **We do not want that.** Do not:

- raise experience, silver or drop rates above what 2007–2009 sources show;
- give new characters strong gear, or treat a later-era "starter" weapon as the starting weapon;
- add catch-up mechanics, level skips or items that trivialise early content;
- balance around "get to the end game fast".

When numbers disagree, prefer the slower, harder 2007–2009 value.

## Data and eras

Research comes from many eras of the game. Every value must keep its source and era:

1. 0.70 client files and 2007–2009 English (IGG) sources — the reference.
2. 2005–2009 Chinese (Snail/Woniu) sources — usually the same numbers; good.
3. Later IGG builds (Atlantis 2010+, 2015–2017 videos and wiki) and BBO 1.9 — use only where
   they look unchanged from 0.70, and label them. Known changes: BBO monster HP is 2x 0.70; quest
   experience is inflated about 6x; some later items (e.g. strong early weapons) did not exist in 0.70.

Never invent a number without marking it as an estimate.

## Assets

No original or BBO game assets go into git. The client reads them from the user's own 0.70 install
(and, only where 0.70 lacks something, from a BBO 1.9 install). Every asset taken from BBO must be
listed in the client repo's `docs/proprietary-assets.md`, so the installer can extract it.
