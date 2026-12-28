# Unity 연동

UniEngine을 Unity에서 사용할 때 본체와 Unity 어댑터를 전달하고 개발하는 기준이다.

| 항목 | 내용 |
| --- | --- |
| 개요 | 본체는 DLL로, UnityEngine을 참조하는 어댑터는 Unity가 컴파일하는 소스 패키지로 전달한다. |
| 목적 | 본체를 Unity와 무관한 .NET Standard 2.1 라이브러리로 유지하면서 Unity 버전에 맞는 어댑터를 제공한다. |
| 구현 | 본체는 NuGet 패키지 BlackThunder.UniEngine, 어댑터는 저장소 unity 폴더의 UPM 패키지 com.blackthunder.uniengine.unity이다. |

## 구성

| 구성 | 위치 | 전달 방식 |
| --- | --- | --- |
| 본체 | src | UniEngine.dll과 XML 문서, 의존 DLL. NuGet 패키지 BlackThunder.UniEngine에는 README·LICENSE·docs와 예제 소스도 함께 들어 있다. |
| Unity 어댑터 | unity | UPM 소스 패키지 com.blackthunder.uniengine.unity. Unity 전용 문서도 함께 들어 있다. |

어댑터를 DLL이 아닌 소스로 전달하는 이유는 Unity 버전 분기가 컴파일 시점에 결정되기 때문이다. .NET에서 빌드한 DLL에는 Unity 심볼이 없어 어댑터를 포함할 수 없고, 특정 Unity 버전으로 빌드하면 그 버전의 분기로 고정된다. 소스 패키지는 소비 프로젝트의 Unity가 자신의 버전으로 컴파일한다.

어댑터 패키지는 세 어셈블리로 나뉜다.

| 어셈블리 | 폴더 | 내용 |
| --- | --- | --- |
| BlackThunder.UniEngine.Unity | Runtime | Spatial System·Selection System의 Unity 구현과 Direct Mapping을 씬에 보여 주는 컴포넌트. UniEngine.dll만 참조한다. |
| BlackThunder.UniEngine.Unity.Editor | Editor | Agency 인스펙터와 EventStream.Editor의 발행. Editor에서만 컴파일한다. |
| BlackThunder.UniEngine.Unity.Entities | Entities | GeoSystem의 Unity ECS 구현과 Burst 시스템. com.unity.entities 1.3 이상이 있는 프로젝트에서만 컴파일한다. |

Editor 어셈블리는 게임이 재생되지 않는 동안 Unity Editor가 갱신될 때마다 EventStream.Editor에 경과 시간을 발행한다. 소비 프로젝트는 구독만 하면 된다. 재생 중의 틱인 EventStream.Main은 소비 프로젝트가 발행한다.

Entities 어셈블리는 선택이다. 어댑터 패키지는 com.unity.entities를 의존성으로 선언하지 않으므로, GeoSystem의 World 구조를 Unity ECS로 쓰려는 프로젝트가 직접 추가한다. 패키지가 있으면 어셈블리의 versionDefines가 UNIENGINE_ENTITIES를 정의하여 컴파일을 켠다.

어댑터는 별도 어셈블리이므로 본체의 공개 API만 사용한다. 어댑터에 필요한 본체 기능은 공개 API로 제공하며, 본체가 어댑터를 위해 internal 접근을 허용하지 않는다. 인스펙터는 Runtime의 internal 설정 인터페이스를 사용하므로 Runtime이 Editor 어셈블리에 internal 접근을 허용한다.

## 소비 프로젝트 연결

1. UniEngine.dll과 의존 DLL을 배치한다. Unity에는 NuGet이 기본으로 포함되어 있지 않으므로 Plugins 폴더, DLL을 담은 UPM 패키지, NuGet 연동 도구 중 하나를 사용한다. Unity는 플러그인 DLL의 참조를 검사하므로 다음 DLL을 함께 둔다. `dotnet publish src/UniEngine.csproj -c Release`가 이 DLL을 모두 모은다.

    - BlackThunder.BlackboxSystem
    - System.Text.Json과 그 의존 DLL인 Microsoft.Bcl.AsyncInterfaces, System.IO.Pipelines, System.Runtime.CompilerServices.Unsafe, System.Text.Encodings.Web

    UniEngine.xml을 UniEngine.dll 옆에 두면 IDE가 API 설명을 표시한다. NuGetForUnity는 패키지의 samples 폴더를 Assets 아래에 풀어 Unity가 예제 소스를 컴파일하게 하므로, 이 도구를 쓸 때는 풀린 samples 폴더를 지운다.
2. Packages/manifest.json에 어댑터 패키지를 추가한다. 커밋을 고정할 때는 Git URL에 패키지 경로와 커밋 또는 태그를 지정한다.

```json
"com.blackthunder.uniengine.unity": "https://github.com/dove-creative/uniengine.git?path=/unity#<커밋 또는 태그>"
```

어댑터를 함께 수정하는 동안에는 `file:<저장소 경로>/unity`로 이 저장소의 unity 폴더를 연결할 수 있다. 상대 경로의 기준은 Unity 프로젝트의 Packages 폴더이다.

어댑터 패키지의 최소 Unity 버전은 2022.3이다. 어댑터 패키지와 본체 NuGet 패키지는 같은 버전 번호를 사용하며, 소비 프로젝트도 같은 버전끼리 사용한다. UPM 패키지는 NuGet 패키지에 대한 의존성을 선언할 수 없으므로 버전 번호로 짝을 맞춘다.

## 개발과 버전 관리

본체 소스는 src, 어댑터 소스는 unity에서 관리한다. src에는 Unity의 .meta와 패키지 파일을 두지 않는다.

unity 폴더는 Documentation~을 뺀 모든 파일과 폴더의 .meta를 저장소에 커밋한다. 씬과 프리팹은 .meta의 GUID로 MonoBehaviour 스크립트를 찾으므로 GUID를 바꾸지 않는다. Git URL로 받은 패키지는 변경할 수 없는 경로이므로 Unity가 .meta를 만들지 않는다. 파일을 추가할 때는 .meta를 함께 커밋한다. Documentation~은 Unity가 가져오지 않는 폴더이므로 .meta를 두지 않는다.

Unity 전용 문서는 unity/Documentation~에, 본체의 규칙을 설명하면서 Unity도 다루는 문서는 docs에 둔다. 두 패키지는 따로 전달되므로 한쪽 문서에서 다른 쪽 패키지로 링크하지 않고, 필요하면 이름으로만 가리킨다.

본체의 공개 API를 바꾸면 어댑터를 함께 고치고 두 패키지의 버전을 함께 올린다. 본체 변경은 NuGet 패키지를 새로 만들어 소비 프로젝트에 반영한다. file 경로로 연결한 어댑터 변경은 Unity의 새로 고침·재컴파일 후 반영된다.

## 빌드

저장소 루트에서 본체를 빌드한다.

```powershell
dotnet build src/UniEngine.csproj -c Release
```

본체의 출력과 중간 파일은 .artifacts/UniEngine 아래에 생성된다. src 안에 빌드 산출물이나 배포 DLL을 두지 않는다.

어댑터는 .NET 빌드에 포함되지 않으며 소비 프로젝트의 Unity가 컴파일한다.
