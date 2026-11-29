# 2026-11-29 Spatial Subject 검증 기록

TRX·NUnit XML과 UniTest stdout에서 읽은 실행 수치이다. 시간대가 붙은 .NET 시각은 한국 표준시이며 Unity 시각은 UTC이다.

## 완료한 실행

- 전체 .NET: 1929/1929 통과, 실패·건너뜀 0. 2026-11-29T18:51:04.5051836+09:00 ~ 2026-11-29T19:02:13.1812758+09:00, 668.676초.
- 최종 Spatial: 196/196 통과, 실패·건너뜀 0. 2026-11-29T18:58:41.9468214+09:00 ~ 2026-11-29T18:59:20.6991308+09:00, 38.752초.
- Unity 2022.3.60f1: 75/75 통과, 실패·건너뜀 0. 2026-11-29 10:00:59Z, NUnit 0.402초.
- Unity 6000.3.18f1: 75/75 통과, 실패·건너뜀 0. 2026-11-29 10:01:00Z, NUnit 0.407초.

전체 .NET 실행은 최종 필터 중단 회귀 사례 두 개를 추가하기 전 빌드이다. 이후 수정한 공통 큐 처리와 두 회귀 사례는 전체 Spatial 196개로 재검증하였다. 이 두 실행의 건수는 중복을 포함하므로 합산하지 않는다. 최종 Unity 실행은 그 큐 수정까지 포함한 현재 소스를 사용한다.

## UniTest 출력 발췌

```text
SpatialAgency2DTests.RandomAgencyLifetimePath(0)
UniTest continuous seed=0 depth=100/100 elapsedMs=402.860 outcome=Passed
SpatialAgency2DTests.RandomAgencyLifetimePath(1)
UniTest continuous seed=1 depth=100/100 elapsedMs=776.876 outcome=Passed
SpatialAgency2DTests.RandomAgencyLifetimePath(2)
UniTest continuous seed=2 depth=100/100 elapsedMs=962.918 outcome=Passed
SpatialAgency3DTests.RandomAgencyLifetimePath(0)
UniTest continuous seed=0 depth=100/100 elapsedMs=1043.624 outcome=Passed
SpatialAgency3DTests.RandomAgencyLifetimePath(1)
UniTest continuous seed=1 depth=100/100 elapsedMs=936.731 outcome=Passed
SpatialAgency3DTests.RandomAgencyLifetimePath(2)
UniTest continuous seed=2 depth=100/100 elapsedMs=708.338 outcome=Passed
SpatialLifetime2DStateTests.RandomLifetimePath(0)
UniTest continuous seed=0 depth=100/100 elapsedMs=4239.136 outcome=Passed
SpatialLifetime2DStateTests.RandomLifetimePath(1)
UniTest continuous seed=1 depth=100/100 elapsedMs=4403.765 outcome=Passed
SpatialLifetime2DStateTests.RandomLifetimePath(2)
UniTest continuous seed=2 depth=100/100 elapsedMs=4445.395 outcome=Passed
SpatialLifetime3DStateTests.RandomLifetimePath(0)
UniTest continuous seed=0 depth=100/100 elapsedMs=4493.523 outcome=Passed
SpatialLifetime3DStateTests.RandomLifetimePath(1)
UniTest continuous seed=1 depth=100/100 elapsedMs=4434.260 outcome=Passed
SpatialLifetime3DStateTests.RandomLifetimePath(2)
UniTest continuous seed=2 depth=100/100 elapsedMs=4514.122 outcome=Passed
SpatialSubject2DStateTests.GroupedContactPath(0)
UniTest continuous seed=0 depth=100/100 elapsedMs=714.702 outcome=Passed
SpatialSubject2DStateTests.GroupedContactPath(1)
UniTest continuous seed=1 depth=100/100 elapsedMs=691.170 outcome=Passed
SpatialSubject2DStateTests.GroupedContactPath(2)
UniTest continuous seed=2 depth=100/100 elapsedMs=706.498 outcome=Passed
SpatialSubject3DStateTests.GroupedContactPath(0)
UniTest continuous seed=0 depth=100/100 elapsedMs=692.120 outcome=Passed
SpatialSubject3DStateTests.GroupedContactPath(1)
UniTest continuous seed=1 depth=100/100 elapsedMs=619.998 outcome=Passed
SpatialSubject3DStateTests.GroupedContactPath(2)
UniTest continuous seed=2 depth=100/100 elapsedMs=678.845 outcome=Passed
```

## 최종 컴파일 진단

```text
Release build: 0 warnings, 0 errors
Common tests boundary : 0 errors; 0 warnings; no Emit.
Common assembly boundary : 0 errors; 0 warnings; no Emit.
Common : 0 errors; 0 warnings; no Emit.
2022.3.60f1 tests boundary : 0 errors; 0 warnings; no Emit.
2022.3.60f1 assembly boundary : 0 errors; 0 warnings; no Emit.
2022.3.60f1 : 0 errors; 0 warnings; no Emit.
6000.3.18f1 tests boundary : 0 errors; 0 warnings; no Emit.
6000.3.18f1 assembly boundary : 0 errors; 0 warnings; no Emit.
6000.3.18f1 : 0 errors; 0 warnings; no Emit.
```

## 실행 중 확인한 실패와 최종 상태

- 최초 제한 환경의 testhost 연결 시간 초과는 테스트 실행 중단이었다. 로컬 통신 가능한 환경에서 재실행하였다.
- 공통 고정 테스트에서 컴포넌트 유효성 실패 시 도메인 Handle 제외 지연과 관찰용 sink의 예외 전달 차이를 확인하였다. 수정 후 최종 Spatial 테스트는 모두 통과하였다.
- 최초 Unity 컴파일의 PhysicsScene 확장 메서드 참조 오류를 수정하였다. 테스트 실행 건수에 포함하지 않았다.
- 첫 Unity 실행은 두 버전 각각 71/73 통과였다. Collider만 파괴했을 때 중계 MonoBehaviour가 즉시 파괴된다고 가정한 이관 테스트를 실제 수명 계약인 다음 접근·Update 감지로 바로잡았다. 혼합 종류·접촉점 갱신을 보강한 최종 실행은 각각 75/75 통과하였다.
- 전체 회귀 중 같은 출력 경로의 재빌드는 testhost DLL 잠금으로 실패했다. 별도 출력 폴더로 최종 Spatial을 검증하고 전체 실행 종료 후 기본 경로의 Release 빌드도 다시 통과하였다.

Player·IL2CPP·대규모 성능과 모든 엔진 콜백 순서 조합은 검증하지 않았다.
