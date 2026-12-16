# Reusable sinking sphinx — 2026-11-05

User brief: after the quiz the sphinx sinks underground, then rises once the carpet has passed, ready for the next team. Existing two-rider consensus and correct-immediate / wrong-five-second rules remain.

## Decisions
- Keep quiz state and movement hold on each carpet. A shared SphinxPassageGate animates the existing station root (statue, dais and trim together); it never writes a team's hold flag. Hiding the shared model must not allow another team to bypass its own quiz.
- Each cleared encounter holds a passage permit while approaching/crossing. Restore after its entire carpet clears the station; if multiple teams have permits, remain lowered until all pass. Use footprint occupancy as an additional guard against rising into any carpet. Retreating beyond the approach band revokes that visit and rearms its quiz; restart/disable withdraws registration.
- Lower smoothly in about1.1s; disable station solid colliders immediately when a permit is granted to preserve immediate movement release. Rise in about1.1s only with no permits and no carpet over the raised footprint. Restore originally enabled colliders only when fully up. A new permit during rising reverses the animation continuously.
- Discover/bind the scene gate on encounter enable so later spawned carpets work. No global 'quiz solved' flag. Two simultaneous quiz panels use separate screen regions and team labels; default team-B keyboard keys differ from team A. No permanent extra carpet, networking system or camera module is introduced.
- Animate a scene transform, preserving source model/prefab assets. Reset and disabled/destroyed objects must not leave passage permits behind. A disabled gate may remain lowered while occupied; no collider can reappear inside a carpet.

## Alternatives
A fixed timer could raise the statue into a slow/stopped carpet. A single global solved flag would skip the next team's question. Per-team permits plus occupancy avoid both without serializing the race behind a global quiz queue.

## Acceptance
Compile and inspect scene assignment; actual Play tests with two temporary teams (slots1/2 and3/4): correct sink/immediate release; wrong five-second wait then sink; whole statue/base below ground; drive straight through without base collision; rise after passage; B held despite hidden model; B's own consensus grants permission; simultaneous cleared teams; reverse approach; retreat/rearm; restart/disable cleanup; new permit during rise; safe footprint occupancy. Check original scene start/one-carpet setup restored and saved. Preview rising/lowered states. No remote push or original model edits.
