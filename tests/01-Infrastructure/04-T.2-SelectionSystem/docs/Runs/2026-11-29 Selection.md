# 2026-11-29 Selection 실행 기록

## 최종 대상 검증

최종 Selection NUnit TRX의 Counters 발췌이다.

```text
total=22 executed=22 passed=22 failed=0 error=0 timeout=0 aborted=0 notExecuted=0
UniTest continuous seed=0 depth=100/100 elapsedMs=366.645 outcome=Passed
UniTest continuous seed=1 depth=100/100 elapsedMs=289.550 outcome=Passed
UniTest continuous seed=2 depth=100/100 elapsedMs=320.474 outcome=Passed
```

최종 Unity NUnit XML의 test-run 속성 발췌이다.

```text
2022.3.60f1: result=Passed total=95 passed=95 failed=0 skipped=0 duration=0.6396254
6000.3.18f1: result=Passed total=95 passed=95 failed=0 skipped=0 duration=0.6198932
```

각 버전에서 기존 Spatial 회귀 75개와 Selection 사례 20개를 실행하였다. 로컬 Test Framework/NUnit은 2022.3에서 1.1.33/1.0.6, Unity 6에서 1.6.0/2.0.3을 사용하였다.

## 정적 분석

```text
Common tests boundary : 0 errors; 0 warnings; no Emit.
Common assembly boundary : 0 errors; 0 warnings; no Emit.
Common : 0 errors; 0 warnings; no Emit.
2022.3.60f1 assembly boundary : 0 errors; 0 warnings; no Emit.
2022.3.60f1 : 0 errors; 0 warnings; no Emit.
6000.3.18f1 assembly boundary : 0 errors; 0 warnings; no Emit.
6000.3.18f1 : 0 errors; 0 warnings; no Emit.
```

Unity 테스트 어셈블리 자체는 정적 분석에 별도로 넣지 않았으며 실제 두 에디터의 PlayMode 컴파일·실행으로 검증하였다.

## 전체 .NET 회귀

최종 전체 Release 실행의 TRX 발췌이다. 종료 코드는 0이다.

```text
total=1953 executed=1953 passed=1953 failed=0 error=0 timeout=0 aborted=0 notExecuted=0
start=2026-11-29T23:19:55.4911624+09:00
finish=2026-11-29T23:24:55.1126711+09:00
elapsedSeconds=299.6215087
```

Selection 22개를 포함한 전체 회귀이다. 최종 작업본의 Selection 소스와 두 Unity 격리 프로젝트의 소스를 정규화하여 비교한 결과 불일치가 없었다. 변경 코드 20개 파일에서 CRLF·후행 공백이 없었고 git diff --check도 통과하였다.

## 중간 실행의 실패와 제한

- 최초 대상 테스트는 샌드박스에서 testhost IPC 연결이 90초 내 성립하지 않아 중단되었다. 일반 프로세스 권한으로 실행한 대상 테스트는 통과하였다.
- 이전 빌드의 전체 회귀는 최종 이벤트 계약 보완 후 중단하였다. 최종 회귀 결과로 계산하지 않는다.
- 이전 전체 테스트가 DLL을 사용하던 중 시도한 재빌드는 MSB3027·MSB3021 파일 잠금으로 실패하였다. 해당 이전 실행을 종료한 뒤 최종 대상 테스트의 빌드·실행이 성공하였다.
- 복원 캐시의 NU1900은 api.nuget.org의 취약성 정보를 읽을 수 없다는 환경 경고이다. 패키지 버전 변경은 없으며 C# 정적 분석 진단과 구분한다.
