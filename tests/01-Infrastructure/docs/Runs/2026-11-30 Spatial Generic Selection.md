# 2026-11-30 Spatial 위치 제네릭·Selection 검증 기록

## 실행 범위

[Spatial 계획](../../04-T.1-SpatialSystem/docs/02.%20Plans.md)과 [Selection 계획](../../04-T.2-SelectionSystem/docs/02.%20Plans.md)을 실행했다. 사용자가 전체 .NET과 Unity 한 버전을 승인했으며 Unity 6000.3.18f1만 PlayMode로 실행했다. Windows·.NET SDK 10.0.404·C# 9, 본체 .NET Standard 2.1, 테스트 .NET 10 Release 환경이다.

## 실행 결과 발췌

| 실행 | 통과 | 실패 | 건너뜀 | 실행시간 |
| --- | ---: | ---: | ---: | ---: |
| 전체 .NET | 1978 | 0 | 0 | 248.202초 |
| 최종 Spatial·Selection | 243 | 0 | 0 | 12.211초 |
| Unity 6000.3.18f1 PlayMode | 97 | 0 | 0 | 0.5788898초 |

.NET 시간은 TRX start~finish, Unity 시간은 NUnit duration이다. Unity 초기화·컴파일 시간은 NUnit 시간에 포함하지 않는다. 최종 범위는 Spatial 214개와 Selection 29개다. 전체 실행과 범위 실행은 중복이며 합산하지 않는다. 전체 실행 후 Unity 테스트를 함께 쓰는 관찰 도우미의 타입 제약을 넓혔고, 최종 범위 실행에서 이를 다시 확인했다. 이후 줄바꿈과 미사용 using만 정리했다.

Unity 결과는 Spatial 기존 75개와 Selection 22개다. 새 2D·3D Snap 사례는 native Ray 위치→GetDesiredPoint, 사각형 선택, 물리 접촉점, Dispose 시 선택 집합 정리와 원본 컴포넌트 종료를 검증한다.

## 최종 범위의 연속 경로

| 테스트군 | seed | 실제/목표 깊이 | elapsedMs | 결과 |
| --- | ---: | --- | ---: | --- |
| SelectionStateTests | 0 | 100/100 | 208.963 | Passed |
| SelectionStateTests | 1 | 100/100 | 223.981 | Passed |
| SelectionStateTests | 2 | 100/100 | 203.412 | Passed |
| SpatialAgency2DTests | 0 | 100/100 | 490.263 | Passed |
| SpatialAgency2DTests | 1 | 100/100 | 414.690 | Passed |
| SpatialAgency2DTests | 2 | 100/100 | 379.317 | Passed |
| SpatialAgency3DTests | 0 | 100/100 | 447.731 | Passed |
| SpatialAgency3DTests | 1 | 100/100 | 315.471 | Passed |
| SpatialAgency3DTests | 2 | 100/100 | 284.559 | Passed |
| SpatialLifetime2DStateTests | 0 | 100/100 | 1163.712 | Passed |
| SpatialLifetime2DStateTests | 1 | 100/100 | 1010.866 | Passed |
| SpatialLifetime2DStateTests | 2 | 100/100 | 1083.793 | Passed |
| SpatialLifetime3DStateTests | 0 | 100/100 | 1081.271 | Passed |
| SpatialLifetime3DStateTests | 1 | 100/100 | 994.062 | Passed |
| SpatialLifetime3DStateTests | 2 | 100/100 | 1018.548 | Passed |
| SpatialSubject2DStateTests | 0 | 100/100 | 192.415 | Passed |
| SpatialSubject2DStateTests | 1 | 100/100 | 181.425 | Passed |
| SpatialSubject2DStateTests | 2 | 100/100 | 170.281 | Passed |
| SpatialSubject3DStateTests | 0 | 100/100 | 170.297 | Passed |
| SpatialSubject3DStateTests | 1 | 100/100 | 180.046 | Passed |
| SpatialSubject3DStateTests | 2 | 100/100 | 166.929 | Passed |

모든 연속 경로는 seed 0·1·2, 깊이 100이다. 각 모델의 세 실행 합계는 60초 미만이다. 다음은 NUnit stdout의 UniTest 완료 행을 테스트군과 함께 발췌한 것이다.

```text
SelectionStateTests: UniTest continuous seed=0 depth=100/100 elapsedMs=208.963 outcome=Passed
SelectionStateTests: UniTest continuous seed=1 depth=100/100 elapsedMs=223.981 outcome=Passed
SelectionStateTests: UniTest continuous seed=2 depth=100/100 elapsedMs=203.412 outcome=Passed
SpatialAgency2DTests: UniTest continuous seed=0 depth=100/100 elapsedMs=490.263 outcome=Passed
SpatialAgency2DTests: UniTest continuous seed=1 depth=100/100 elapsedMs=414.690 outcome=Passed
SpatialAgency2DTests: UniTest continuous seed=2 depth=100/100 elapsedMs=379.317 outcome=Passed
SpatialAgency3DTests: UniTest continuous seed=0 depth=100/100 elapsedMs=447.731 outcome=Passed
SpatialAgency3DTests: UniTest continuous seed=1 depth=100/100 elapsedMs=315.471 outcome=Passed
SpatialAgency3DTests: UniTest continuous seed=2 depth=100/100 elapsedMs=284.559 outcome=Passed
SpatialLifetime2DStateTests: UniTest continuous seed=0 depth=100/100 elapsedMs=1163.712 outcome=Passed
SpatialLifetime2DStateTests: UniTest continuous seed=1 depth=100/100 elapsedMs=1010.866 outcome=Passed
SpatialLifetime2DStateTests: UniTest continuous seed=2 depth=100/100 elapsedMs=1083.793 outcome=Passed
SpatialLifetime3DStateTests: UniTest continuous seed=0 depth=100/100 elapsedMs=1081.271 outcome=Passed
SpatialLifetime3DStateTests: UniTest continuous seed=1 depth=100/100 elapsedMs=994.062 outcome=Passed
SpatialLifetime3DStateTests: UniTest continuous seed=2 depth=100/100 elapsedMs=1018.548 outcome=Passed
SpatialSubject2DStateTests: UniTest continuous seed=0 depth=100/100 elapsedMs=192.415 outcome=Passed
SpatialSubject2DStateTests: UniTest continuous seed=1 depth=100/100 elapsedMs=181.425 outcome=Passed
SpatialSubject2DStateTests: UniTest continuous seed=2 depth=100/100 elapsedMs=170.281 outcome=Passed
SpatialSubject3DStateTests: UniTest continuous seed=0 depth=100/100 elapsedMs=170.297 outcome=Passed
SpatialSubject3DStateTests: UniTest continuous seed=1 depth=100/100 elapsedMs=180.046 outcome=Passed
SpatialSubject3DStateTests: UniTest continuous seed=2 depth=100/100 elapsedMs=166.929 outcome=Passed
```

## 실패·경고와 한계

- 최초 제한 환경에서 testhost IPC 연결이 시간 초과되어 테스트가 시작되지 않았다. 허용된 일반 프로세스 환경에서 실행했으며 연결 실패를 테스트 건수에 넣지 않았다.
- 최초 Spatial·Selection 범위는 239개 중 237개 통과·2개 실패였다. 관찰 도우미가 SnapHandle을 차원별 ColliderHandle로 캐스팅하던 오류를 수정했으며 신규 계약 20개와 최종 범위에서 통과했다.
- 첫 Unity 실행은 테스트 도우미의 이전 제네릭 제약·Pose 접근으로 컴파일에 실패하여 테스트 결과가 없었다. 도우미를 새 계약으로 수정한 뒤 97개가 통과했다.
- 정적 분석기는 처음에 .NET 전용 테스트까지 Unity NUnit으로 분석했다. 실행기와 같은 Unity 테스트·관찰 도우미만 대상으로 수정했다. 공통·Unity 어댑터 경계는 오류 0·경고 0, Unity 테스트에는 해당 부분집합에서 할당하지 않는 관찰 필드의 CS0649 경고 4개가 있다.
- Release 빌드는 오류 없이 완료되었다. 기존 NuGet 취약성 피드에 접근하지 못한 NU1900 경고가 남아 있으며 취약성 정보 조회 완료를 의미하지 않는다.
- Unity 2022.3은 이 작업의 실행 대상에서 제외했다. 사용자 요청 전 소스 정적 진단만 완료했으며 실행 검증으로 세지 않는다. Player·IL2CPP·대규모 성능·실제 마우스 조작·Rapier는 미검증이다.
