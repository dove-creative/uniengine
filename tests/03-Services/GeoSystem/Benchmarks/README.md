# GeoSystem 벤치마크

같은 망을 세 가지 방법으로 만들고 Tracer를 움직여 비교하는 측정 도구이다. Agency를 바꾸거나 더할 때, 그리고 ECS World가 필요한 규모인지 정할 때 사용한다. 측정 결과는 [World 테스트 결과](../World/docs/03.%20Results.md)의 속도에 정리한다.

## 비교 대상

| 이름 | 내용 | .NET | Unity |
| --- | --- | :---: | :---: |
| Objects | World 없이 도메인 객체인 Node·LinearSegment·Tracer만 쓴다. | O | O |
| GeoAgencyBasic | 본체의 기본 Agency이다. | O | O |
| GeoAgencyUnity | Unity ECS의 Agency이다. | | O |

## 구성

| 파일 | 역할 |
| --- | --- |
| `GeoSystemBenchmarks.csproj` | .NET 측정 프로젝트이다. 테스트 프로젝트와 별도로 빌드하며 `dotnet test`에 포함되지 않는다. |
| `GridNetwork.cs` | 측정할 격자 도로망과 Tracer의 처음 자리이다. |
| `Subject.cs` | 비교 대상이 할 일을 정한다. |
| `ObjectSubject.cs`, `AgencySubject.cs` | 도메인 객체와 Agency의 구현이다. |
| `Measurement.cs` | 예열하고 시간·메모리·할당량을 잰다. |
| `Program.cs` | .NET에서 조합마다 프로세스를 띄워 비교표를 출력한다. |
| `Unity` | Unity ECS의 구현과 Unity에서 실행할 테스트이다. .NET 빌드에서는 비어 있다. |

## 실행

측정하는 동안에는 다른 무거운 작업을 하지 않는다.

### .NET

끝의 숫자는 반복 횟수이며 기본값은 3이다. 세 번 반복하면 2분쯤 걸린다.

```powershell
dotnet run -c Release --project tests/03-Services/GeoSystem/Benchmarks -- 3
```

### Unity

com.unity.entities가 있는 격리 프로젝트에서 실행한다.

1. [World 테스트 계획](../World/docs/02.%20Plans.md)의 Unity 실행처럼 `unity` 폴더를 연결하고 본체와 의존 DLL을 둔다. UniTest는 필요 없다.
2. 이 폴더와 `Unity` 폴더의 `.cs` 파일을 Editor 테스트 어셈블리에 복사한다. 어셈블리는 UniEngine.dll과 BlackThunder.UniEngine.Unity.Entities, Unity.Entities, Unity.Collections, Unity.Mathematics, Unity.Burst를 참조한다.
3. 별도 프로세스의 EditMode 테스트로 `-releaseCodeOptimization -testFilter BlackThunder.UniEngine.Benchmarks.GeoSystemBenchmarks`를 붙여 실행한다. Explicit 테스트이므로 이름을 지정해야 실행된다.
4. 로그에서 `[Benchmark]`로 시작하는 줄이 결과이다.

## 측정 방식

- 노드는 Tracer 하나에 1.6개꼴이고 구간의 길이는 10이다. Tracer는 구간 위의 무작위 자리에서 시작하여 한 번에 0.2씩 가고, 노드에서는 가장 곧은 구간으로 이어 간다.
- 모든 대상이 같은 자리에서 시작하므로, 끝난 뒤 위치의 합이 다르면 실패로 처리한다.
- 작은 망으로 1.5초 예열한 뒤 이동은 100번, 나머지는 20번 재어 중앙값·평균·가장 느린 값을 구한다. 평균과 가장 느린 값에는 가비지 수집이 들어간다.
- .NET에서는 조합마다 별도 프로세스를 띄우고 같은 종류의 코어 두 개에 고정한다. Unity에서는 한 프로세스에서 차례를 바꾸어 세 번 잰다.

| 작업 | 내용 |
| --- | --- |
| Build | 망 전체와 Tracer를 만든다. |
| Move | 모든 Tracer를 움직이고 새 자세를 구한다. |
| Read | 모든 Tracer의 자세를 읽는다. Agency는 TracerData를 꺼낸다. |
| Read components | Unity ECS의 컴포넌트에서 자세를 바로 읽는다. |
| Scan | 노드 세 개를 참조하는 엔티티를 전체에서 찾는다. 도메인 객체는 연결을 직접 가지고 있어 이 작업이 없다. |
| Memory | 망을 만들고 한 번 움직인 뒤 늘어난 메모리이다. |
