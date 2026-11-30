# Landscaping 연동 전 UniEngine 검증

RabbitTownStory의 Landscaping 구현에 앞서 위치 제네릭 Spatial·Selection 작업본 전체를 재검증했다.

| 대상 | 통과 | 실패 | 건너뜀 | 환경 |
| --- | ---: | ---: | ---: | --- |
| 전체 .NET Release | 1,978 | 0 | 0 | .NET SDK 10.0.404, 본체 netstandard2.1 |
| Spatial·Selection Unity PlayMode | 97 | 0 | 0 | Unity 6000.3.18f1 |

전체 .NET은 `dotnet test tests/UniEngine.Tests.csproj -c Release`로 실행했다. 최초 샌드박스 실행은 testhost 로컬 연결 시간 초과로 중단되어, 호스트 통신이 가능한 환경에서 같은 빌드로 다시 실행했다. 최초 빌드에서는 NuGet 취약성 정보 서버 연결 경고가 있었으며 컴파일은 성공했다.

Unity는 Selection 테스트의 `docs/RunUnity.ps1`을 사용해 원본 작업본으로 격리 프로젝트를 다시 구성했다. NUnit 실행시간은 0.4441753초이며 에디터 준비시간은 포함하지 않는다.

원시 결과는 `.artifacts/LandscapingValidation/landscaping-dependency.trx`와 `tests/bin/SelectionUnity/6000.3.18f1/results.xml`에 생성했다. 출력 폴더는 Git에서 제외한다. 이번 검증은 Player·IL2CPP 빌드나 수동 마우스 조작을 포함하지 않는다.
