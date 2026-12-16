# Sphinx O/X encounter

The DesertCarpetSandbox scene's carpet has SphinxQuizEncounter and SphinxQuizKeyboardInput. Within 20m of the sphinx's course distance, both riders must answer before the carpet can pass. All lateral positions are included. StartDistance=586 does not start a quiz prematurely.

## Rules and keyboard preview
- 1P: Q = O, E = X. 2P: O = O, P = X. Existing A/D/Z/C/R paddling and restart remain.
- One answer waits for the partner. Each rider can submit once per request. Different answers count as a wrong answer (since 2026-11-08): the team gets the five-second penalty and the result caption reads "두 사람의 답이 달라서 땡!". There is no second attempt.
- Matching correct answers show the result and hold movement for one gameplay second. Matching wrong answers hold it for five gameplay seconds, then release. No re-answer during the penalty. No automatic forward impulse on release.
- Each team answers one question per race. Retreating after clearing never rearms the quiz; reapproaching restores its passage permit. Restart and component disable cancel motion requests and release the hold. Other scene activity and the race clock are not frozen.
- The bank contains 79 user-supplied questions (SPH046 removed) from 2026-11-05; question 3 is X with user approval. Other answer keys follow the supplied table. Previously unrelated explanations are removed. The existing asset GUID is preserved.
- A team draws randomly while excluding the other team's assigned question ID, including a question already cleared. Simultaneous and staggered arrivals therefore receive different questions. The two teammates still agree on one O/X answer; the opposing team never needs to wait.

## Reusable sinking gate
The scene's `Sphinx | quiz encounter` root has SphinxPassageGate. Its original statue, dais and trim move together about 1.1 seconds down/up; source model assets are unchanged. Correct answers (or completion of the five-second penalty) grant that carpet a passage permit. The station's solid colliders turn off immediately and its entire visible model sinks below the sand.

The gate rises only after every permitted carpet fully clears the station and no carpet occupies its footprint. A second team still gets its own mandatory question while the shared statue is hidden. Simultaneous permits keep the gate down for both teams. A new permit during rising smoothly reverses the motion. Reset/disable withdraws that encounter's permit; an occupied passage remains safe until vacated.

For a second team, set the encounter's player slots to 3 and 4 before activating/spawning it. Its default keyboard bindings become 3P T=O/Y=X and 4P I=O/U=X. Custom Inspector bindings are preserved. The two active question panels appear side by side. The saved sandbox still has one carpet; a second carpet was created temporarily only for Play verification. This shared local scene behavior does not add network replication or the external camera module.

## Camera module connection (not yet installed in this project)
Connect an adapter on Unity's main thread to the component's AnswersRequested(encounter, requestId) and AnswersClosed(encounter, requestId) events. Request CIRCLE_O (arms above the head) and ESCAPE_X (crossed arms at the chest) separately for FirstPlayerSlot and SecondPlayerSlot. Slots follow the proposed motion-signal-contract's 1-based numbering.

On a recognized gesture call `encounter.SubmitMotion(requestId, playerSlot, motionCode)`. True means the answer was accepted, not that it was correct. Only the two configured slots, current request and O/X codes are accepted; duplicates, stale responses and all other gestures are ignored. Cancel both camera requests when AnswersClosed fires. Once both players have answered the request closes, whether the answers match or not; there is no fresh request after a mismatch. Use the pair (encounter, requestId) when routing multiple carpets.

Do not route the quiz's ESCAPE_X gesture to emergency escape. Disable the keyboard adapter when the real camera takes over. If connecting after a quiz has already begun, check State==Answering and request its current RequestId once. No global IMotionSource types were added because that API is still a proposal owned by the motion module.

## Approved question data
`Assets/_Project/Resources/Desert/SphinxQuizQuestionsDraft.json` keeps its existing path/GUID but now contains 80 USER_APPROVED entries (SPH001–SPH080). Fields: id, category, question, boolean answer, explanation, source. Runtime chooses randomly excluding the opposing team's assigned ID. Older 100-question output files are historical drafts, not the runtime bank.

The user has not approved the questions for production. No DB table, migration, API, seed insertion or external upload was performed. The data shape can be imported into PostgreSQL after review and connected to the encounter through a replacement question bank.

## Verification
Actual Play checks and their measured results: output/desert/sphinx-quiz-play-verification.txt. This includes same-frame keyboard answers, consensus retry (the rule before 2026-11-08), timing, all-width/reverse encounter, movement hold, stale/duplicate/other-player rejection and restart/disable recovery. Camera recognition itself is outside this verification.

Reusable gate verification: `output/desert/sphinx-passage-play-check.txt` records 30 PASS / 0 FAIL from actual Unity Play. Two temporary teams completed sequential, simultaneous and reverse passage without obstacle contacts; hidden-model quiz isolation, separate keyboard bindings/panels, five-second penalty, retreat rearm, restart cleanup, interrupted rise and occupied-footprint safety passed. `sphinx-passage-play-check.cs.txt` contains the executed harness. `sphinx-two-team-quiz.png`, `sphinx-lowered.png` and the five `sphinx-gate-*.png` captures show the runtime states.

Persistence: `sphinx-passage-save-check.txt` confirms the reopened scene retains one carpet, start 586/lane 0, the raised station at its original position, two enabled base colliders and both gate references. Enter Play only after the editor's scene changes are saved in a separate completed operation. `sphinx-passage-saved-smoke.txt` verifies the saved scene's quiz, permission, sinking and restored gate in a fresh Play session.

Automation note: keep the exit-Play command separate from the Play verification script. Unity RunCommand's analyzer treats any `EditorApplication.isPlaying = false` assignment, even in a later callback, as an edit-mode operation and exits Play before running that script. The final saved-scene smoke used a guarded Play-only script and passed all four checks before a separate exit command.

## 2026-11-05 verification
20 runtime checks pass in output/desert/quiz-80-checks.txt: simultaneous and staggered distinct questions, independent answer/penalty state, five-second hold, retreat/reapproach without a second quiz, and new-race reset. Actual split-screen capture: output/desert/quiz-80-split.png. Unity console errors: 0. Earlier retreat-rearm results above describe the previous rule, now replaced.

`n2026-11-05 디자인 변경: 제공 PNG 3개 사용, 플레이어 답변 수신 시 노란 버튼. 정답은 기존 즉시해제를 대체하여 정답판 2초 정지 후 해제, 오답은 땡판5초. output/desert/quiz-design-checks.txt 13PASS, quiz-design-recognized.png 및 quiz-design-results.png 확인.
`n패널은 상단13%에서 최대높이46%로 표시한다. 실제 경기 키보드 O/X:1P Q/E,2P O/P,3P T/Y,4P I/U. Game 뷰 KeyDown 이벤트를 사용한다. 스핑크스 도로폭21m, 외곽고정벽은 별도 루트이며 곡선 충돌여유 포함. 검증 quiz-native-keyboard-check.txt, quiz-passage-final.txt.

## Latest water, timing and typography verification
- Current timing supersedes the earlier results below: correct 1 second, wrong 5 seconds. Title and player numbers use the UI font with uniform scale; the supplied panel art remains.
- Water movement uses the union of the pond and road. Underwater sand terrain does not block movement; other solid obstacles remain active.
- water-font-checks.txt: 31 PASS (12 pond directions, water height/movement, independent 1s/3s release). water-road-exit-checks.txt: 7 PASS, actual rowing from water to road, 29.19m travel, max horizontal step 0.222m and vertical step 0.202m. quiz-real-font-final.png confirms normal text proportions and visible camera HUD.
- The earlier water-transition-checks.txt straight-line test reached a non-road shore (pond boundary 1, obstacle hits 0); its failed distance assumption is retained. The independent exit test follows the actual road opening without a production-code change.
