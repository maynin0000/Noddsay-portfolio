# 결과 화면 UI

결과 화면(`NodleihiPage.Result`)은 시작·캐릭터 선택·맵 선택 화면과 같은 Hyper Casual UI Pack 1.0 에셋을 사용한다. 화면 구조는 `NodleihiFlow.Layout.BuildResult`가 만들고, 팩 아트와 배치는 에디터 도구 `ResultScreenPalette`가 `ResultPresentationSettings` 에셋의 값으로 입힌다. 런타임 바인딩(`ResultTeamMediaView`, `NodleihiVictoryStage`, 다시하기·선택으로 리스너, `NodleihiFlow`가 쓰는 라벨 경로)은 그대로 유지된다.

## 표시 흐름

1. 첫 화면 상단에는 `{팀 이름} 우승!`과 이번 경기 두 팀의 기록을 표시한다. 왼쪽에는 기존 3D 승리 춤과 트로피, 고개를 숙이고 눈물을 흘리는 패배 팀을 함께 배치한다.
2. 오른쪽 **우리들의 추억**에는 팀별 폴라로이드, 페이지 번호, 이전·저장·다음 버튼이 처음부터 보인다. 기존 하이라이트 재생과 PNG/MP4 저장 바인딩을 유지한다.
3. 폴라로이드 아래 숫자가 **5 → 4 → 3 → 2 → 1**로 줄어든다. `ResultRevealDirector`는 `Time.unscaledTime`을 사용하며, 사진 버튼을 눌러도 카운트다운을 건너뛰지 않는다.
4. 5초 뒤 추억 화면이 페이드아웃되고 큰 맵 랭킹·상위 3팀 시상대·다음 목표·리벤지 버튼이 차례로 나타난다. 순위표는 **1·2·3위 + 이번 경기 완주 팀들의 순위**를 중복 없이 표시한다. 중간과 끝에서 생략된 순위는 `…`로 나타낸다.
5. 마지막 화면 하단에는 **리벤지 한 판!**·**선택으로**만 표시한다. 왼쪽 아래 추억 복귀 버튼과 저장 성공 토스트는 제거했다. 앨범은 결과 페이지를 실제로 떠날 때 해제한다. 내부 `ShowMemories()` 호환 경로는 선택·텍스처 유지 검증에만 사용한다.

## 데이터: `Assets/_Project/Settings/UI/ResultPresentation.asset`

`ResultPresentationSettings`가 결과 화면의 모든 수치와 아트를 갖는다. 좌표는 1280×720 캔버스, 왼쪽 위 원점(y 아래 방향)이며 다른 화면 설정 에셋과 같은 규칙이다. 코드를 고치지 않고 에셋 값을 바꾼 뒤 적용 도구를 다시 실행한다.

- Pack artwork: 보드·카드 스프라이트, 왕관·재시작·홈 아이콘, 제목 폰트(`MapTitle`)와 외곽선 머티리얼(`MapHeadingOutline`). 비어 있으면 설치 도구가 팩 기본 에셋으로 채우고 9-slice 테두리를 맞춰 가져온다.
- Header: `VictoryBadge/Label`은 맵·캐릭터 화면과 같은 흰 글자·네이비 외곽선이다. 기존 런타임 라벨 경로를 유지한다.
- Records: `Ranks`는 흰 글자와 반투명 네이비 기록 두 줄이다. `Chemistry/Text`는 저장 상태 바인딩을 위해 남기되 화면에서는 숨긴다.
- Team albums: `TeamPhoto0/1`은 (750,160), (1008,160)의 246×392 흰 폴라로이드다. 작은 기울기·그림자와 `ResultPaperTapeGraphic`의 반투명 연두색 종이테이프를 사용한다. 저장·이전·다음은 기존 Hyper Casual 팩 버튼과 `MapButtonFeedback`을 사용한다. 사진이 없으면 빈 안내와 비활성 저장 버튼을 표시한다. 빨강·파랑 영상과 이전 첨부 사진은 에디터 검증용이며 런타임 기본 사진으로 등록하지 않는다.
- Celebration: `VictoryViewport`는 (6,150)의 728×532 영역이다. 기존 1340×980 렌더 텍스처 비율을 유지한다. 승리 춤과 패배 포즈는 경기 캐릭터를 건드리지 않는 별도 복제 모델이다.
- Ranking: 최신 사용자 수정 이미지에 맞춰 `MapRanking`은 (30,104), 너비 716의 밝은 샴페인색 반투명 패널이다. 금색 테두리의 1위 행, 금·은·동 왕관과 큰 순위·팀명·시간을 표시한다. 현재 경기에서 가장 높은 순위의 팀만 청록색으로 강조한다. `ResultGlassSurface`와 `ResultFrostedGlass.shader`로 둥근 유리 테두리·안쪽 반사·부드러운 그림자를 그린다. 정적인 강가/스튜디오 원본을 화면 좌표로 9회 샘플링하고 채도를 낮춰 흐린 유리 안쪽을 만든다. GrabPass나 동적 캐릭터의 화면 캡처는 사용하지 않는다. 흰 글자는 브라운 계열 외곽선으로 구분한다.
- Hall of fame: 최신 수정 이미지에 따라 상단에 **우승팀** 배지와 금색 월계수·팀 이름·기록을 표시한다. 기존 `08_Ranking.prefab`의 시상대·왕관을 재사용하며 `ResultHallOfFameStage`가 실제 캐릭터 6명을 한 아틀라스 카메라에 그린다. 1위는 춤추고 2·3위는 눈물을 흘린다. 스킨의 실제 버텍스로 크기와 발바닥 높이를 보정하고, 카메라 하단과 시상대 접촉면을 일치시킨다. 과거 팀은 기존 랭킹과 같은 대표 캐릭터를 사용하고, 이번 경기 팀은 실제 선택 캐릭터를 사용한다.
- Character look: 첨부된 Char01 FBX와 Char02·03·04·05·06·08 ZIP의 모델·텍스처가 현재 원본과 SHA-256 기준으로 동일함을 확인했다. 원본 모델·게임플레이 재질은 유지한다. 결과 전용 복제 재질의 반사·매끄러움을 줄이고 무대 조명을 낮춰 얼굴의 과도한 하이라이트를 줄인다.
- Reference motion/effects: 결과 클로즈업의 `ReferenceCheer`는 팔을 올리고 무릎을 크게 드는 별도 동작이다. 트로피는 한 캐릭터가 아래에서 받쳐 높이 든다. `ReferenceSeated`는 얼굴을 앞으로 보이는 앉은 울음 자세이며 실제 스킨의 최저점으로 발·꼬리를 바닥에 맞춘다. 이 두 옵션은 기본값이 꺼져 있어 기존 경기·다른 승리 연출에 적용되지 않는다. `ResultCloudMesh`는 매끄러운 구체 결합으로 만든 하나의 입체 구름이며 Lit 재질로 조명을 받는다. 패배 캐릭터 눈마다 맺혔다가 뚝뚝 떨어지는 큰 눈물 방울·착지 파문·캐릭터 앞에 점점 커지는 눈물 웅덩이(줄처럼 흐르는 눈물은 두지 않는다. 시작점은 `NodleihiCharacter.defeatTearOrigins`에 기록한 캐릭터별 눈 아래 가장자리이고, 손으로 얼굴을 가려도 보이도록 직교 카메라 쪽으로 당겨 그린다)·입체 빗방울·반투명 물웅덩이·파문·승리 반짝임은 런타임 3D 오브젝트다. 숨겨진 첫 화면 카메라의 애니메이션 계산은 중단하며 페이지 이탈 시 생성 메시·재질을 해제한다.
- Facial limitation: 확인한 선택 모델 8종의 `SkinnedMeshRenderer.sharedMesh.blendShapeCount`는 모두 0이며 눈꺼풀·입을 제어하는 얼굴 뼈가 없다. 기존 `defeatExpressionMesh`는 결과 전용 입 주변 변형 사본이다. 참고 이미지의 감은 웃는 눈·활짝 웃는 입·찡그리며 우는 눈을 그대로 재현한 얼굴 에셋은 현재 없다. 몸 포즈와 날씨 이펙트 수정만으로 참고 이미지와 동일한 얼굴을 구현했다고 판단하면 안 된다. 동일한 표정을 위해서는 캐릭터별 얼굴 메시·텍스처 보정과 웃음/울음 표정 키 제작이 추가로 필요하다.
- Background: 첫 화면은 `Art/UI/Nodleihi/Result/warm-studio-v2.png`의 빈 스튜디오 배경에 실제 캐릭터·트로피·앨범을 올린다. 배경은 built-in image_gen으로 만들었으며 프롬프트는 같은 폴더의 `.prompt.txt`에 보관한다. 최신 참고 이미지에 맞춰 세 개의 검은 스튜디오 조명과 밝은 금색 벽·바닥을 생성했다. `ResultStudioTone.shader`와 `ResultStudioGold.mat`의 추가 색보정은 현재 중립값이다. 실제 우승 팀에는 Spot Light를 사용한다. 5초 전환 시 스튜디오는 사라지고 기존 강가 배경이 `backgroundOpacity`(0.82)로 나타난다. 밝은 베이스를 사용하며 사진·캐릭터·UI의 투명도와 독립적이다.
- Timing: `podiumSeconds`(5), `revealFadeSeconds`(0.45), `revealStagger`(0.08)가 자동 전환과 랭킹 등장 간격을 정한다.

## 도구

- `noddsay > UI > Apply Result Hyper Casual UI` (`ResultScreenPalette.Install`): `NodleihiUIRoot.prefab`의 결과 페이지를 설정 에셋 값으로 제자리에서 다시 꾸미고 `Screens/07_Result.prefab` 사본을 갱신한다. 손으로 옮긴 위치는 에셋 값으로 돌아가므로 배치는 에셋에서 바꾼다.
- `noddsay > Nodleihi > Apply Winner Celebration`과 `Build New Frontend`는 결과 페이지를 다시 만든 뒤 같은 팔레트를 자동으로 적용한다.
- 파일 자동 실행기(`Builds/Automation/request.txt`): `result-ui`(적용), `review-result`(Play 검증 시작), `result-report`(결과 읽기).

## 검증

- `noddsay > Product > Review Result and Smile Shutter` (`ResultSmileShutterReview`): 합성 하이라이트·사진으로 두 팀 앨범, 독립적인 이전/다음, PNG·MP4 실저장, 5~1 카운트다운, 승리 춤·눈물 오브젝트, 생략 순위 표시, 추억 화면 복귀 시 미디어 유지, 화면 이탈 시 해제를 검사한다. `Artifacts/ResultSmileShutter/review.txt`, `countdown-5/3/1.png`, `ranking-reveal.png`에 결과를 남긴다. 실제 네 사람의 카메라·웃음 추론을 검증한 것은 아니다.
- `flow-smoke`(`FrontendFlowSmoke`)는 실제 경기 후 결과 → 다시하기 ×3 → 선택으로 흐름에서 앨범 바인딩과 버튼을 검사한다.
