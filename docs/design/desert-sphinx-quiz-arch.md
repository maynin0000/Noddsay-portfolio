# Sphinx O/X encounter — 2026-11-04

User brief: mandatory quiz on meeting the sphinx; both riders must give the same O/X answer. Correct releases immediately. Wrong locks movement for five seconds, then releases. Camera module is being developed elsewhere; use keyboard now and expose its future motion input. Prepare 100 draft questions for review, not production database insertion.

## Decisions
- Encounter: route-distance band covering the entire sphinx plaza, rather than a narrow trigger collider which players can bypass. Use circular distance so startDistance=586 does not trigger early. Trigger before physical contact with the statue; support reverse approach.
- Movement: add a small hold API and Restarted event to DesertCarpetController, following KeyboardRowingBoat's crocodile hold precedent. Do not disable the whole controller or alter global time; UI and restarting must remain responsive. Clear speed and yaw momentum on entering hold.
- State: Waiting -> Answering -> Cleared (correct) or Penalty -> Cleared (wrong, five gameplay seconds). One encounter per lap/restart. One answer cannot release the pair. Different answers clear both selections and request another attempt on the same question. Duplicate, expired, wrong-slot and non-O/X signals are ignored. Restart/disable clears hold and cancels outstanding requests.
- Input: player 1 uses Q=O / E=X, player 2 uses O=O / P=X, avoiding existing A/D/Z/C/R controls. Public request/close events and SubmitMotion(requestId, playerSlot, motionCode) use existing proposed CIRCLE_O / ESCAPE_X codes and 1-based slots. Keep these local to the encounter rather than implementing the unfinished global motion source contract. Camera recognition is not included.
- Questions: a serializable JSON preview bank, with stable id, category, question, boolean answer, explanation and source. Five categories with 20 drafts each, balanced O/X. This can later be supplied from the DB. Do not add a backend service or apply a migration before content approval.
- UI: readable Korean question, both players' selection/status, mismatch retry and penalty countdown; no answer timeout or extra penalty. Correct feedback does not delay movement. Existing course, scenery and controls remain.

## Stages / acceptance
1. Inspect existing motion/DB/controller and evaluate plan.
2. Implement controller hold, encounter and keyboard adapter; wire current desert scene and JSON bank. Compile in Unity and review code.
3. Play verification: no early start trigger; center/both shoulders/reverse trigger; no movement/steering while answering; one answer does not resolve; mismatch retries; both correct release immediately; both wrong remain held at 4.9s and release at 5s; duplicate/stale/other-slot signals ignored; restart/disable clears hold; no re-trigger once passed. Preview Korean UI. Count/validate 100 draft records and review source facts.

No new dependencies, production DB changes, push, or edits to other themes.

## Update 2026-11-08: disagreement is a wrong answer
User decision: a team answers together, so when the two players give different answers the team gets the wrong-answer result (five-second penalty, caption "두 사람의 답이 달라서 땡!") instead of being asked again. This replaces the mismatch retry in the State, UI and acceptance items above. The request closes after both answers either way.
