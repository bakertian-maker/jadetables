# Jade Tables – 90-Day Development & Growth Plan

**Period:** 18 December 2026 – 18 March 2027  
**Website:** https://www.jadetables.com

## Status at 28 December 2026

The collection is seven weeks ahead of plan and traffic is growing, but no gameplay is being measured yet.

| Measure | Plan baseline (18 Dec) | 28 Dec 2026 | March target |
|---|---:|---:|---:|
| Live games | 8 | 20 | 15 |
| Weekly active users (21–27 Dec) | 37 | 68 (+89% on the week before) | 150–250 |
| Weekly sessions (21–27 Dec) | 59 | 119 (+98%) | 300–500 |
| Sessions per active user | 1.59 | 1.75 | 2.0 |
| Key events in Google Analytics | – | 0 | Tracked for every game |

- Games 9–20 are built: Chinese Dark Chess, Jungle Chess, Chinese Checkers, Chinese Poker, Taiwanese Mahjong, Sichuan Mahjong, Riichi Mahjong, Go (9×9, 13×13, 19×19), Tiến lên, Tractor, Run Fast and Four-player Junqi.
- The daily Xiangqi puzzle and 18+ classic endgames with a "classic of the week" are live (section 16, first candidate).
- Game 21, the Three Kingdoms city game (富甲三国), is built; its latest version waits for the next release.
- Gaps: the analytics events in section 6 are built (28 December) but count nothing until the next release, and the key events still have to be marked in Google Analytics (section 6). Daily users peaked on 24 and 27 December (about 22 and 19).

## 1. Project objectives

Complete the 15-game collection, establish reliable gameplay, increase Google visibility and collect player data to guide future development.

| Metric | Baseline | Target |
|---|---:|---:|
| Live games | 8 | 15 |
| Weekly active users | 37 | 150–250 |
| Weekly sessions | 59 | 300–500 |

Keep the platform free, advertisement-free, without compulsory registration or real-money gambling during this period.

## 2. Development programme

| Phase | Timing | Objective |
|---|---|---|
| Catalogue expansion | 18 Dec–15 Feb | Release seven additional games |
| Shared platform improvements | Dec–Feb | Reduce duplicated development and improve reliability |
| Homepage improvement | February | Present the complete catalogue |
| Analytics and SEO | Throughout | Measure gameplay and improve discoverability |
| Organic promotion | January onwards | Attract genuine players |
| Individual game improvements | 15 Feb–18 Mar | Improve games based on evidence |

## 3. Complete the game collection

The original proposed release schedule is provisional and subject to checking the existing catalogue and reusable code.

| Game | Proposed addition | Complexity | Target release |
|---|---|---|---|
| 9 | Chinese Dark Chess (暗棋) | Low–medium | 25 Dec |
| 10 | Jungle Chess (鬥獸棋) | Medium | 1 Jan |
| 11 | Chinese Checkers (跳棋) | Medium | 8 Jan |
| 12 | Chinese Poker (十三張) | Medium | 15 Jan |
| 13 | Taiwanese Mahjong (台灣麻將) | High | 25 Jan |
| 14 | Sichuan Mahjong (四川麻將) | High | 5 Feb |
| 15 | Japanese Mahjong (立直麻將) | Very high | 15 Feb |

Reuse board components, card graphics and Mahjong infrastructure where practical. Defer Go and Guandan if they delay the initial collection. Release dates must not override rule accuracy or stability.

### Suggested release checklist

- [ ] Verify rules, scoring and edge cases.
- [ ] Test computer opponents and multiplayer where supported.
- [ ] Test desktop and mobile layouts.
- [ ] Check English, Traditional Chinese and Simplified Chinese translations.
- [ ] Publish game instructions and landing page.
- [ ] Verify analytics events and error reporting.
- [ ] Release only after critical defects are resolved.

## 4. Shared platform improvements

| Ref | Task | Priority |
|---|---|---|
| PL-01 | Standardised game selection interface | High |
| PL-02 | Common game settings menu | High |
| PL-03 | Shared multiplayer room system | High |
| PL-04 | Common invitation and sharing system | High |
| PL-05 | Automatic multiplayer reconnection | High |
| PL-06 | Standardised game result screen | High |
| PL-07 | Common sound and volume controls | Medium |
| PL-08 | Shared translation system | High |
| PL-09 | Common mobile layout components | High |
| PL-10 | Shared computer difficulty settings | Medium |
| PL-11 | Centralised error reporting | High |
| PL-12 | Shared analytics event tracking | High |
| PL-13 | Game history framework | Medium |
| PL-14 | Shared leaderboard framework | Medium |
| PL-15 | Common theme and appearance settings | Low |

Keep individual game rules and scoring independent while sharing common services where practical.

## 5. Homepage improvement

**Target: February**

Original positioning: **The Home of Traditional Chinese Games** — 15 Classic Games. Three Languages. One Platform.

- Mahjong and tile games
- Board and strategy games
- Card games
- Recently added games, popular games, instructions and recently played games
- Prominent Explore All Games action and language selector (EN / 简 / 繁)
- Free play, no ads, no downloads and no gambling

## 6. Google Analytics development

**Start immediately.**

| Event | Purpose |
|---|---|
| `game_selected` | Identify popular games |
| `game_started` | Measure actual gameplay |
| `game_completed` | Measure completed games |
| `game_abandoned` | Identify incomplete games |
| `play_again` | Measure replay behaviour |
| `room_created` | Measure multiplayer interest |
| `room_joined` | Measure multiplayer participation |
| `invite_shared` | Measure organic referrals |
| `game_error` | Identify technical problems |
| `tutorial_completed` | Measure learning engagement |
| `language_changed` | Identify language preferences |

Include relevant parameters such as game name, mode, difficulty, duration and language. Do not send personally identifiable information to Google Analytics. Track starts, completions and completion rate by game; distinguish internal testing from genuine player activity where possible.

### How the events work (built 28 December 2026)

- Sent straight to the existing Google Analytics property; Tag Manager needs no changes. Only visitors who accept analytics cookies are counted, so the numbers are lower than the real ones. Compare games with each other and week with week.
- Each player counts their own games: two friends in one game are two `game_started`. Reloading the page doesn't count again.
- `game_completed` has `ending`: `finished`, `resigned`, or `knocked_out` (out while the others play on).
- `game_abandoned` means the player left the table before the end. They may come back and finish, so work out the completion rate as `game_completed` ÷ `game_started`.
- Solitaire counts from the first pair, a daily puzzle from the first move, and classic endgames under `xiangqi-classics`.
- `tutorial_completed` comes only from the Three Kingdoms guide, the only one so far. `game_error` has `error_kind`: `page` or `connection`.
- Development copies of the site send nothing.

To do once in Google Analytics (Admin), after the release:

- [ ] Mark `game_started`, `game_completed` and `room_created` as key events.
- [ ] Add event-scoped custom dimensions: `game`, `play_mode`, `difficulty`, `ending`, `site_language`; and a custom metric `minutes` (standard unit).

## 7. SEO and Google visibility

Begin before all 15 games are complete.

| Content | English | Traditional Chinese | Simplified Chinese | Total |
|---|---:|---:|---:|---:|
| Game landing pages | 15 | 15 | 15 | 45 |
| Game rules | 15 | 15 | 15 | 45 |
| Beginner guides | 15 | 15 | 15 | 45 |
| Total | 45 | 45 | 45 | 135 |

Publish original, useful content rather than thin automatically generated pages.

### Suggested SEO checklist

- [ ] Verify Google Search Console and submit sitemap.
- [ ] Check indexing and crawlability.
- [ ] Add unique titles and descriptions.
- [ ] Configure appropriate canonical and language-alternate URLs.
- [ ] Add internal links between games, rules and guides.
- [ ] Monitor impressions, clicks and indexing issues weekly.

## 8. Free marketing and promotion

| Channel | Activity | Frequency |
|---|---|---|
| Facebook | Chinese community groups | Twice weekly |
| YouTube Shorts | Gameplay demonstrations | Twice weekly |
| TikTok | Highlights and tutorials | Twice weekly |
| Reddit | Relevant gaming discussions | Weekly |
| Xiaohongshu | Chinese-language game content | Twice weekly |
| WhatsApp | Private game invitations | Ongoing |
| WeChat | Chinese community sharing | Ongoing |
| Website | Publish game guides | Weekly |

Respect community promotion rules. Avoid paid advertising initially.

### Chinese New Year campaign — 6 February 2027

**Bring Your Family Together** — Play Mahjong and traditional Chinese games with family and friends around the world. Play free at JadeTables.com.

Year of the Goat. Prioritise having most games ready before the festival; consider a festive homepage theme, seasonal posts and family multiplayer invitations.

## 9. Improve each game individually

**Target: 15 February–18 March and ongoing.**

| Assessment area | Weight |
|---|---:|
| Game rules and reliability | 25% |
| Mobile usability | 20% |
| Computer opponent quality | 15% |
| Graphics and animations | 15% |
| Multiplayer experience | 15% |
| Instructions and tutorials | 10% |

Aim for an internal quality score of at least 85/100. Fix critical rule or security defects regardless of score. Prioritise improvements using actual usage and feedback.

## 10. Traffic growth targets

Illustrative scenarios, not forecasts.

| Month | Conservative | Target | Strong growth |
|---|---:|---:|---:|
| Dec | 37 | 37 | 37 |
| Jan | 50 | 75 | 100 |
| Feb | 75 | 150 | 250 |
| Mar | 100 | 250 | 500 |
| Apr | 150 | 400 | 800 |
| May | 200 | 600 | 1,500 |
| Jun | 300 | 1,000 | 2,500 |

| KPI | Baseline | March target | June target |
|---|---|---|---|
| Available games | 8 | 15 | 15 improved |
| Weekly active users | 37 | 150–250 | 1,000 |
| Weekly sessions | 59 | 300–500 | 2,000 |
| Sessions per active user | 1.59 | 2.0 | 2.0+ |
| Game completion rate | Unknown | 80% | 90% |
| Day-7 retention | Unknown | 15% | 20% |
| Advertising | None | None | Review |

Recalibrate targets once reliable gameplay and retention data are available.

## 11. Development priorities and resource allocation

Prioritise new games until the catalogue is complete, while maintaining critical fixes, shared infrastructure, analytics and SEO. Defer nonessential features.

## 12. Immediate action plan — next seven days

Suggested actionable checklist:

- [ ] Confirm the final 15-game list and identify reusable components.
- [ ] Begin Game 9 development.
- [ ] Test existing games for critical rule, mobile and multiplayer defects.
- [ ] Implement and verify core gameplay analytics events.
- [ ] Review Search Console and existing game landing pages.
- [ ] Prepare the next release and its instructions.
- [ ] Conduct Sunday development and analytics review.

## 13. Features to postpone

| Feature | Recommended timing |
|---|---|
| Google AdSense | After establishing substantial traffic |
| Premium membership | After establishing loyal players |
| Paid advertising | After validating retention |
| Native iOS and Android apps | After optimising web version |
| Complex tournaments | After building an active community |
| Advanced achievements | After completing 15 games |
| Public chat | After establishing moderation capabilities |
| Games 16–30 | After improving initial 15 |

## 14. Overall roadmap

| Stage | Period | Objective |
|---|---|---|
| Build the collection | 0–3 months | 15 games, analytics, SEO, New Year campaign |
| Improve quality | 3–6 months | Individual upgrades, bots, mobile and multiplayer |
| Build community | 6–9 months | Optional accounts, matchmaking, rankings, daily challenges |
| Evaluate commercial opportunities | 9–12 months | Advertising, premium themes, sponsorships and expansion |

## 15. Strategic direction

**Build → Release → Measure → Improve → Grow → Monetise.**

Treat Jade Tables as a long-term digital asset. Each game adds a potential entry point; improvements encourage players to return.

### Weekly Sunday review template

| Metric | This week |
|---|---|
| Live games | |
| Active users | |
| Sessions | |
| Games started | |
| Games completed | |
| Search impressions | |
| Search clicks | |
| Most popular game | |
| Technical issues / feedback | |
| Next week's priorities | |

## 16. After the first 15 games

*Added 24 December 2026.* Start once the collection is complete and the first round of individual improvements (section 9) is done.

### One website or two

Add new games to Jade Tables first: they share its visitors, accounts and search ranking from the first day. Widen the positioning from "Chinese games" to "table games from Asia" when the first non-Chinese game is released; the name does not need to change.

A separate website is for games that need a different audience:

- a whole Western collection (Bridge, Hearts, Spades, Cribbage, Backgammon);
- a different style or audience, such as arcade or children's games;
- a game here that has grown large enough to deserve its own name.

It would be its own project, and could reuse the rooms, accounts, languages and update mode.

### Candidate games

| Order | Game | Why | Languages at release |
|---|---|---|---|
| 1 | Daily puzzle (Xiangqi or Mahjong) | Needs no opponent; a reason to come back each day | English, Chinese |
| 2 | Go (圍棋) on a 9×9 board | Best-known missing game; a strong computer player is hard on larger boards | English, Chinese |
| 3 | Tien Len ("Thirteen") | Close to Big Two, so much of its code may be reusable | English, Chinese, plus one Vietnamese rules page as a test |
| Later | Sudoku and other solo puzzles | Playable while few people are online | English, Chinese |
| Later | International Chess, Reversi | Small "More games" category; Chess with a "Chess and Xiangqi" comparison page | English, Chinese |
| Later | Original games (quick Mahjong, Dou Dizhu variants) | Unique to the site, but nobody searches for them yet | English, Chinese |
| On hold | Shogi, Janggi | Mainly played in Japan and Korea | Would need Japanese or Korean |

Modern commercial games (Uno, Rummikub, Catan) have protected names and artwork. Avoid them, or use an original name and design after legal advice.

### Languages

- Release in English, Simplified Chinese and Traditional Chinese only.
- To test another country, add one rules page in its language, linked to the game.
- Translate the whole site only if that page brings steady visitors. Each language adds about 1,000 short texts plus rules, emails and search descriptions, a native speaker's check, and extra work for every later game.

### How to decide what comes next

- [ ] Release the daily puzzle and one new game.
- [ ] Compare their visits and completed games with the existing games for about two months.
- [ ] If they do well, continue down the list.
- [ ] If they attract a clearly separate group of players, consider a second website.

## 17. Plan from 28 December 2026

*Added 28 December 2026.* With 20 games live, the next three months move from adding games to measuring and improving them, with the Three Kingdoms series as the one big new line.

### Priorities, in order

| Order | Work | Timing | Why |
|---|---|---|---|
| 1 | Send the section 6 analytics events from every game and mark `game_started`, `game_completed` and `room_created` as key events | First week of January | Every later decision depends on knowing which games are played and finished |
| 2 | Finish and release game 21, the Three Kingdoms city game (富甲三国) | January | Already in development; our own design and a story for promotion |
| 3 | Improvement round 1: score all 20 games with section 9 and fix the lowest first | January–February | The plan's own next phase, now started early |
| 4 | Chinese New Year campaign (6 February 2027) | Prepare from mid-January | Family multiplayer invitations, festive home page, seasonal posts |
| 5 | Search pages: a beginner guide for each game in three languages | January–March | Every game has a lobby and rules page in three languages; none has a separate beginner guide yet |
| 6 | Game 22, the Three Kingdoms strategy campaign (starter) | Start after the New Year campaign | Largest project so far; see its plan |

### Improvement round order

Start with the games most people play; until analytics data arrives, use this order: Mahjong games (Hong Kong, Taiwanese, Sichuan, Riichi), Xiangqi, Big Two, Dou Dizhu, Guandan, then the rest. For each game check rules and edge cases, phone layout, computer opponents, first-time help and translation, aiming for 85/100 (section 9). Known items to include: Four-player Junqi labels are small on phones; Go bots on 19×19 are weaker than on small boards.

### Improvement round 1: Mahjong scorecard (28 December 2026)

Marks out of 100 for each area, before any fixes; the total uses the section 9 weights. The marks are a judgement based on reading the code, computer-only matches, and trying each game in a desktop browser set to phone and computer screen sizes. No real phone was used.

| Area | Weight | Hong Kong | Taiwanese | Sichuan | Riichi |
|---|---:|---:|---:|---:|---:|
| Rules and reliability | 25% | 72 | 78 | 76 | 84 |
| Phone use | 20% | 45 | 48 | 45 | 38 |
| Computer players | 15% | 60 | 62 | 58 | 82 |
| Graphics and animation | 15% | 55 | 58 | 50 | 62 |
| Playing with friends | 15% | 80 | 80 | 80 | 80 |
| Instructions | 10% | 60 | 60 | 62 | 65 |
| **Total** | | **62** | **65** | **62** | **69** |

What to fix, in order (ticked items were fixed on 28 December; the marks above are from before):

1. [x] All four: pressing Discard twice quickly on the last tile in the hand stops the page with "Something went wrong" (reloading brings the table back).
2. [x] All four, phone upright: later in a hand the player's own tiles are below the bottom of the screen; outside Taiwanese they are only 24 px wide.
3. [x] Riichi, phone sideways: the hand is below the bottom of the screen.
4. [x] All four: the hand result's "Next hand" button is out of sight on phones.
5. [x] Hong Kong, Taiwanese, Sichuan: add difficulty levels (Riichi has three). Done 29 December 2026: Beginner, Medium, Difficult, each measured to beat the level below.
6. [x] All four: tile sounds and movement when tiles are drawn, discarded and claimed. Done 29 December 2026.
7. [x] Hong Kong, Taiwanese, Sichuan: show which tiles a ready hand is waiting for, as Riichi does. Done 29 December 2026, with how many are unseen, what each discard would leave, and a mark on Hong Kong waits below the minimum faan.
8. [x] All four: short first-game guide. Done 29 December 2026: tips at the table, one at a time, remembered by the browser.
9. [x] Done 29 December 2026. Small: Nine Gates (九蓮寶燈) as a Hong Kong limit hand; "1 points" in Sichuan results. (The English "Hint" label and the overlapping text in the table centre are fixed.)
10. [ ] Options to consider: three-tile exchange (换三张) in Sichuan, flowers in Hong Kong, announcing a ready hand in Taiwanese.

### Improvement round 1: Xiangqi, Big Two and Dou Dizhu scorecard (29 December 2026)

Marked the same way as the Mahjong games, before any fixes: a judgement based on reading the code, computer-only matches, and trying each game in a desktop browser set to five phone and computer screen sizes. No real phone was used, and rooms with two or more people were read in the code, not played.

| Area | Weight | Xiangqi | Big Two | Dou Dizhu |
|---|---:|---:|---:|---:|
| Rules and reliability | 25% | 88 | 80 | 78 |
| Phone use | 20% | 58 | 35 | 62 |
| Computer players | 15% | 84 | 68 | 74 |
| Graphics and animation | 15% | 68 | 50 | 58 |
| Playing with friends | 15% | 82 | 80 | 78 |
| Instructions | 10% | 66 | 60 | 64 |
| **Total** | | **75** | **63** | **70** |

What to fix, in order (ticked items were fixed on 29 December; the marks above are from before):

1. [x] Big Two, all phones: the player's cards and the Play, Hint and Pass buttons are partly or fully below the bottom of the screen, upright and sideways. Guandan, Tiến lên and Tractor use the same table layout, and had the same problem. Done for all four, and for short laptop screens.
2. [x] Dou Dizhu: a winning play can be missed. When the extra cards of an airplane would have to be a pair (444555 with 66), the table says "Nothing beats it: pass", Hint is switched off, and the computer players miss it too. The cards can still be picked and played by hand. Rare: no case in about 2,000 computer hands.
3. [x] Big Two and Dou Dizhu, small phones: the result's "Next" button is out of sight, and so are Dou Dizhu's own cards on a small phone held upright. Done for all seven card games.
4. [x] Xiangqi, phones: held sideways the pieces are only 17–22 px wide; upright, the "your turn" line and the Hint, draw and resign buttons are below the board, off the screen. Done: sideways the pieces are now 29–34 px.
5. [x] Xiangqi: take back a move against the computer (悔棋). Any number of times until the game ends. A game with a move taken back is saved but does not change the rating or the opening book.
6. [x] All three: sounds for cards and pieces, and cards that move from the hand to the table. (Xiangqi pieces already slid.)
7. [x] Hints: Big Two and Dou Dizhu offered the lowest play that is allowed, not a good one; Xiangqi hints came from the Medium computer player. Done: all three now ask the Difficult computer player, which may advise passing. Against three Medium players, following the hints wins 27% of Big Two deals (was 15%).
8. [x] All three: first-game tips at the table, as Mahjong has. Done: goal, leading, following, bidding and bombs in the card games; how each piece moves in Xiangqi, the first time it is picked up.
9. [x] Computer players: Dou Dizhu Medium farmers worked together poorly (the landlord won 74% of all-Medium hands); Big Two Difficult was only a little better than Medium. Done: Medium farmers now share the work, and the landlord wins 55%. Big Two Difficult tries its choices out on random deals: alone against three Medium players it wins 32% of deals (was 28%; an equal player wins 25%). Dou Dizhu Difficult was not changed.
10. [x] Options: A-2-3-4-5 straights in Big Two, as a choice when starting a game; picking cards before your turn in Big Two and Dou Dizhu; robbing the landlord (抢地主) and doubling in Dou Dizhu, as choices when starting a game.

### The Three Kingdoms series

| Game | Plan | Status |
|---|---|---|
| 21. Three Kingdoms city game (富甲三国): buy and upgrade cities, collect tolls, salary from the court | [Plan, spec, rules and content](https://claude.ai/artifact/C7BgPApCLzYRxAaV4MHg4R) | Built; latest version waits for the next release |
| 22. Three Kingdoms strategy campaign (群雄逐鹿): single-player campaign from 190 AD, with saves | [Starter plan](https://claude.ai/artifact/GHcnv6PZEF3gpg5oZGEJiW) | Planned; 7 open questions |
| Legendary battles: 20 short stages from the novel | Part of game 22's plan | Option to build before the full campaign |

Both games share one set of art (map, cities, officer portraits), so the art made for game 21 lowers the cost of game 22.

### Updated targets

| KPI | 28 Dec | March | June |
|---|---:|---:|---:|
| Live games | 20 | 21–22, all 20 improved once | 22+ |
| Weekly active users | 68 | 200–300 | 1,000 |
| Weekly sessions | 119 | 400–600 | 2,000 |
| Game completion rate | Unknown | Measured for every game | 85% |
| Day-7 retention | Unknown | Measured | 20% |

### Next seven days

- [x] Add the analytics events (28 December).
- [ ] After the release: set up the key events and custom dimensions (section 6) and check them in Google Analytics' real-time view.
- [ ] Push the latest commits and deploy.
- [x] Continue game 21 to a first playable release.
- [ ] Write the improvement scorecard for all 20 games.
- [ ] Choose the New Year campaign's featured games and posts.
- [ ] Sunday review with the template in section 15.

## Planning assumptions and version notes

This Markdown edition preserves the original 90-day plan, rather than silently replacing it with the later discussion about international games. The seven proposed additions, dates, branding and traffic targets are provisional; source code and development capacity have not been reviewed. Interactive trackers, images and charts from the conversation are represented as static tables or suggested Markdown checklists; missing tracker details have been reconstructed as practical suggestions rather than claimed as original content.

A later discussion proposed testing international Chess, Reversi and Solitaire within the first 15 games and retaining a single domain. That proposal is not incorporated into the original schedule above. Section 16 now covers expansion after the first 15 games, with international Chess and Reversi as later candidates.

Updated 28 December 2026: added the status table at the top and section 17. The original sections are kept as written; where they disagree, section 17 is current.
