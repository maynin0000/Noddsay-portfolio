# 게임 오디오 연결

사용자가 제공한 9개 원본을 Assets/_Project/Resources/Audio에 포함한다. 폭포는 실제 첨부된 WAV를 사용한다. Lobby/River/Desert/Waterfall은 streaming, 짧은 효과음은 DecompressOnLoad.

- Character/Map/Tutorial/Camera 인식대기: Lobby 반복. 화면간 같은곡은 재시작하지 않는다.
- 모션확인 완료 카운트다운: 해당맵 BGM 시작, volume0.32. 출발 후0.55. 취소하면 Lobby로복귀.
- Title/Result에는 이 BGM을 정지한다. 랜딩영상 자체오디오는 변경하지 않는다.
- Pickup: ItemPickupBox 실제획득 성공시. 룰렛확정까지 기다리지 않는다.
- Boost: RiverBoostPad 발동성공시1회.
- Stun: 통나무 충돌(S15P31A206-283부터 기절은 없고 충돌 알림으로만 재생) 또는 아이템 기절적용성공시. 벽충격에는 재생하지 않는다.
- Finish: RaceSession 팀별 최초완주기록시1회, 강/사막공통.
- Waterfall: 강보트가 물위에서 공중하강할때루프, 마지막낙하팀착수/리셋/비활성시종료.
- Click: 기존 Unity UI Button onClick에 중복없이연결, 새로생성된버튼도재검색. 기존 AudioListener.volume음소거설정을그대로따른다.

GameAudio는 자동생성되는 영속2D소스관리자. 두 분할카메라에서도 동일음악/폭포를중복재생하지않는다.
검증로그: output/desert/audio-checks.txt, audio-countdown-checks.txt, audio-river-checks.txt. 실제재생상태/물리접촉/신호출력검증과 사람이스피커로듣는최종볼륨조정은구분한다.

검증완료: audio-checks 22PASS, audio-countdown-checks 8PASS, audio-river-final 8PASS. 최초river검사는 trigger접수전.12초검사로 실패하여 접수시점을검사하는독립물리테스트로그보존. 출력단일샘플0이후 audio-signal-check에서 믹서출력30프레임 maxRMS0.1872408,dsp4.117초,virtualfalse확인. 실제사람의스피커청취/음량선호평가는별도.
## 사막 반복과 기절음 보정 (2026-11-05)

- 원본 Desert.mp3와 Stun.mp3는 그대로 보존한다.
- DesertLoop.wav는 PCM 원본의 4~172초 뒤에 172~176초와 0~4초를 cosine 보간으로 교차페이드한 파일이다. 길이172초, 반복의 마지막 샘플은 원본4초 직전, 첫 샘플은4초이므로 경계가 원본 내부와 동일하게 연결된다.
- 원본의176초 이후 종료부/정적구간은 재생하지 않는다. importer는 streaming Vorbis quality0.85.
- Stun은 전용 AudioSource volume0.8, PlayOneShot gain3(+9.54dB)를 사용한다. 새기절은 기존한음성을재시작하므로 중첩클리핑을피한다.
- 기절음 재생 중에만 BGM을기준음량의70%로낮추고 끝나면약0.15초에복원한다. 중복기절시감쇠누적없음, countdown기준0.32 및 경기0.55 유지.
- 비교: Stun 원본peak0.2425/RMS0.0511. 보정후이론peak0.5821. 원본Desert179초-34dB,180초-97dB,181초무음. 파생WAV경계delta0.013916은원본4초경계delta와정확히같다.
- 반복 미리듣기: output/desert/desert-loop-preview.wav (끝6초+시작6초).
- 보정검증: stun-mix-final.txt 10PASS COMPLETE, 혼합출력peak0.7078<1, 반복duck누적없음 및 경기/카운트다운복원. loop-output-trace.txt에서압축후최종믹서40샘플모두출력(minRMS0.03099),171.9626→0.0693초반복확인. 최초AudioSource.GetOutputData의0샘플검사실패는보존하고AudioListener최종믹서검증과구분. 실제청취판단은12초미리듣기파일로확인가능.

## 추가 효과음·승리 BGM (2026-11-06)

| 키 | 파일 | 재생 시점 | 원본 대비 |
|---|---|---|---|
| QuizWrong | QuizWrong.mp3 | 스핑크스 퀴즈 오답이거나 두 사람 답이 다를 때(`SphinxQuizEncounter.SubmitMotion`) | 원본 그대로 |
| QuizCorrect | QuizCorrect.mp3 | 같은 위치, 정답일 때 | 원본 그대로 |
| CharacterSelect | CharacterSelect.wav | 1P~4P 캐릭터 지정(`SelectCharacter`의 `Session.Replace` 성공, 슬롯 변경 포함), 랜덤 배정 성공 시. 선택 해제(같은 썸네일 다시 누르기)는 제외 | 앞 무음 242 ms 제거. 같은 프레임의 일반 Click은 생략 |
| Countdown | Countdown.wav | 출발 신호등 첫 불(3)이 켜질 때 한 번. 출발 전 취소되면 정지, 출발 후에는 끝까지 재생 | 앞 52.6 ms 제거. 삐 소리 0.003/1.004/2.005/2.994초 = 불 3·2·1(1초 간격)과 출발 |
| Wings | Wings.wav | 날개 아이템 사용 성공 시(`RaceItemEffects.TryUse`) | 0~1초만 사용, 끝 80 ms 페이드 |
| Siren | Siren.mp3 | 세이렌 아이템 사용 성공 시(상대 팀 기절의 Stun과 함께) | 원본(세이렌.mp3, 2.06초) 그대로 |
| LightningArrow | LightningArrow.mp3 | 번개 화살 아이템 사용 성공 시 | 원본 그대로 |
| Victory | Victory.mp3 | 결과 화면에 우승팀이 있을 때 바로(`ShowResult`). 결과 화면을 벗어나면 정지 | 원본(이미 17~22초 구간, 5.07초) 그대로 |

- Countdown과 Victory는 각자 전용 AudioSource(volume 0.8)를 써서 그 소리만 멈출 수 있다. 나머지는 effects 소스의 PlayOneShot.
- 음량 보정(`GameAudio.Gain`, PlayOneShot 배율): QuizCorrect ×3(+9.5 dB), Finish ×1.6(+4.1 dB), QuizWrong ×1.25(+1.9 dB). 원본 유효 레벨이 각각 -23.7/-19.5/-16.5 dB로 아이템 효과음(-14~-15 dB)보다 작다. 배율이 1보다 큰 소리는 재생 길이 동안 Stun과 같은 방식으로 BGM을 70%(-3.1 dB)로 낮춘다(`duckUntil`, 겹치면 더 늦은 끝 시각 유지). 그래서 BGM 대비 크기는 정답 +12.6 dB, 도착 +7.2 dB, 오답 +5.0 dB 커진다.
- 배율만 올린 첫 시도(×3/×2/×1.5, BGM 감쇠 없음)는 사막 경기 BGM과 합친 출력 피크가 도착음·오답음에서 1.000에 닿아 폐기했다. 현재 값으로 사막 경기 중 4회씩 측정한 믹서 출력 피크: 정답 0.836~0.881, 도착 0.697~0.765, 오답 0.841~0.916(BGM만 0.500).
- Countdown 정지 조건: 카운트다운이 끝나기 전에 취소되면(코루틴이 살아 있는 상태) 항상 멈춘다. 정상 출발은 코루틴을 먼저 비운 뒤 Navigate(Race)하므로 출발음이 끝까지 난다.
- Victory를 재생할 때 effects 소스를 멈춘다. 2팀이 유예 시간 안에 들어와 같은 프레임에 경기가 끝나면 Finish 도착음이 승리 BGM 앞을 덮지 않는다. 끊긴 소리의 BGM 감쇠 기록(`duckUntil`)도 지워서, 결과 화면에서 바로 선택 화면으로 가도 Lobby BGM이 낮게 시작하지 않는다.
- Play 검증(정상 흐름, 사막): 1P~4P 확정·슬롯 교체·랜덤 각 CharacterSelect 1회(클릭 생략), 신호등 3/2/1 점등 시 클립 0.021/1.003/2.005초, START 3.07초 후에도 재생 유지, 결과 화면 즉시 Victory 재생·이탈 시 정지, 날개/번개 화살/퀴즈 오답·정답 각 1회. 세이렌(맵 테스트 경로, HUD UseItem): 1팀·2팀 사용 각각 Stun+Siren 2회, 상대 기절 3초, 사용 후 1.0/1.8초 재생 중·2.4초 종료, 쿨다운 거절은 소리 없음·아이템 유지.
- 세이렌은 Siren 사용음과 상대 팀의 Stun(기절)이 같은 프레임에 함께 난다(2026-11-06 추가). 두 소리 합산 최대 진폭 0.81로 1 미만(Stun+번개 화살은 0.86).
- 원본 8개(세이렌 포함)는 사용자 제공 파일이며, 잘라낸 3개는 Unity로 PCM 디코드한 뒤 16-bit WAV로 저장했다.
