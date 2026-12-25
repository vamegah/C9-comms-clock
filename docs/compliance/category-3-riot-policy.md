# Category 3 — Riot Policy and Legal-Notice Audit

**Audit date:** 2026-12-24 (repository audit; not legal advice or Riot approval)

**Project:** C9 CommsClock — Cloud9 x JetBrains Hackathon, Category 3 Event Mini Game

**Audit scope:** Source, data, assets, UI, IPC, package and repository documentation present in the working tree. This audit does not inspect a published artifact or obtain a legal determination.

## Official policy evidence

The following Riot Developer Portal pages were consulted on 2026-12-24:

| Official source | Version/date shown by source | Exact relevant evidence |
|---|---|---|
| [Riot Developer Portal — General Policies](https://developer.riotgames.com/policies/general) | “Last updated: May 29, 2025.” | Core policies say “Do not create or develop games utilizing Riot’s Intellectual Property (IP)” and “Products cannot closely resemble Riot’s games or products in style or function.” The page also requires this boilerplate “in a location that is readily visible to players”: “`[Your product] isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.`” |
| [Riot Developer Portal — League of Legends developer policy](https://developer.riotgames.com/docs/lol) | Page content consulted 2026-12-24; no publication date/version identified in the fetched page. | The page repeats the no-Riot-IP/no-close-resemblance policies and states for products serving players that registration applies “regardless of whether or not you use our API.” |

The General Policies page's Product Registration section says products in the Riot Games ecosystem must be registered and audited through the Developer Portal, and that new features or changes must be audited. The page also prohibits betting/gambling and cryptocurrency/blockchain products, and prohibits alternatives to official skill-ranking systems. The official policy may change; verify the current text before any submission or release.

## Project evidence and risk assessment

- The current source/data search found no direct Riot-owned character, ability, item, product, or logo names; no Riot artwork files are present. `assets/CREDITS.md` says no assets are included.
- The source contains no explicit HTTP client, web request, TCP/UDP client, or GRID integration. F4 uses named pipes for local IPC. This source search is not a published-artifact network-isolation test and does not prove a global offline guarantee.
- The implemented scenario schema and presentation still use `minute`, `gold_diff`, objective scores, `alive_us`/`alive_them`, `River`/lane/base zones, and coaching calls named `CALL_FORCE_OBJECTIVE`, `CALL_TRADE_SIDE`, `CALL_RESET_SCALE`, and `CALL_BAIT_AND_COLLAPSE`. The deterministic fixture generator produces 120 synthetic instances of that schema. Even without direct Riot assets or trademarks, this combination creates a **high originality/resemblance risk** under the official style/function policy.
- The current design-model disclaimer, “Design model, not a prediction,” is not the Riot legal notice. The exact mandatory text supplied in the project task is:

> C9 CommsClock isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games, and all associated properties are trademarks or registered trademarks of Riot Games, Inc.

- The exact Riot notice was not found in the player UI, About/Legal area, `locales/en.json`, or an automated exact-text test. The visible design-model disclaimer must remain separate; it cannot substitute for this notice.

## Registration applicability — human decision required

No Riot API or GRID integration is present, and no credentials, Riot account, Developer Portal registration, product audit, or Riot approval were created or claimed. API independence alone is **not** evidence of an exemption: the official policy's scope is products in the Riot Games ecosystem, and the League-specific page says player-serving products should register regardless of API use.

Given the current League-like coaching/game-state concept, treat registration and audit as potentially applicable. The planned original fictional arena may change that classification, but this repository audit cannot decide it. Before submission, the hackathon organizer or qualified compliance/legal reviewer must answer:

1. Is an independently original, offline event mini-game presented at a Cloud9 booth within Riot's third-party ecosystem for purposes of the current policy?
2. Is Developer Portal registration/audit required for the hackathon build, and if so, who is the authorized product owner and reviewer?
3. Does the proposed original arena design sufficiently avoid Riot IP and close resemblance in style or function?

Until answered, do not claim exemption, Riot approval, registration, or legal certification. Do not create an account, credentials, or live API integration as a workaround.

## Required follow-up controls

- Preserve the exact Riot notice in the fixed, readable player About/Legal area; the focused headless test now verifies its exact text, visibility, keyboard focusability, and screen-reader automation name.
- Keep “Design model, not a prediction” as a separate explanatory notice where relevant.
- Rework the game identity, scenario content, decisions, scoring, layout, and visuals as an independent concept; renaming the current League-like fields alone is insufficient. Obtain approval for the replacement scenario schema, authored scenarios, and scoring formula before generating data.
- Maintain original/verified asset provenance and an automated prohibited-content/credits check before adding assets.
- Re-check the official policies and resolve the registration decision before any hackathon submission or public distribution.

## FR-11 implementation follow-up — 2026-12-25

- Added the verbatim legal notice to `locales/en.json` and the player’s fixed About / Legal footer in `src/ui/MainWindow.axaml`, with the screen-reader name and player view-model binding.
- `PlayerUiTests.RiotLegalNoticeIsExactReadableAccessibleAndPersistent` passed as a focused headless test, verifying exact text, 19-DIP size, keyboard focusability/tab-stop eligibility, automation name, and visibility in Idle, ShowState, Decision, and Reveal.
- The absence finding above describes the 2026-12-24 audit snapshot. The implementation and focused test do not establish Riot approval, resolve the originality/resemblance risk, or answer the Developer Portal registration question.