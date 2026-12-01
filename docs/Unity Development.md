# Unity 공동 개발

UniEngine의 src 폴더는 .NET 프로젝트와 Unity 로컬 UPM 패키지가 공유하는 원본 소스이다. Unity 프로젝트에서 패키지의 코드를 수정하면 이 저장소의 파일이 변경된다. 소스를 복사하거나 DLL을 교체할 필요가 없다.

## 연결

1. RabbitTownStory에서는 상위 작업공간의 packages/uniengine에 저장소를 복제한다. `git clone --recurse-submodules https://github.com/dove-creative/uniengine.git packages/uniengine`을 상위 RabbitTownStory 폴더에서 실행하면 작업 지침 서브모듈도 초기화된다.
2. 예전 빌드에서 생성한 src/bin과 src/obj가 있다면 Unity 패키지를 연결하기 전에 src 밖으로 옮기거나 제거한다. 현재 .NET 빌드는 .artifacts/UniEngine에 산출물을 생성한다.
3. 소비 프로젝트에 com.dovecreative.uniengine.dependencies 패키지를 배치한다. RabbitTownStory의 Packages에 있는 패키지는 Blackbox System 0.2.1, System.Text.Json 10.0.14와 전이 의존 DLL, Editor 전용 UniTest 0.4.3을 제공한다. 이 패키지는 공개 레지스트리에 배포된 것으로 가정하지 않는다.
4. Unity Package Manager의 로컬 패키지 추가에서 이 저장소의 src/package.json을 선택한다. RabbitTownStory의 manifest.json에는 `file:../../packages/uniengine/src`를 사용한다. 상대 경로의 기준은 Unity 프로젝트의 Packages 폴더이다.
5. 기존 UniEngine.dll을 제거하고 소비 어셈블리의 references에 UniEngine을 추가한다. precompiledReferences의 UniEngine.dll 항목은 제거한다.

Unity 패키지와 .NET 프로젝트는 같은 소스 파일을 사용하지만 컴파일 설정은 각각 UniEngine.asmdef와 UniEngine.csproj·Directory.Build.props에서 관리한다. Unity 조건부 공간 시스템 래퍼는 Unity에서만 활성화된다. UniEngine 소스 어셈블리는 필요한 외부 DLL을 명시적으로 참조한다.

## 개발과 버전 관리

소스와 .meta는 UniEngine 저장소에, 게임 코드와 패키지 연결 설정은 게임 저장소에 커밋한다. 소스 변경은 Unity의 새로 고침·재컴파일 후 반영된다. Auto Refresh를 끈 경우 수동으로 새로 고친다.

로컬 경로는 커밋을 고정하지 않으며 체크아웃의 미커밋 변경도 사용한다. 게임 버전을 재현하려면 함께 사용한 UniEngine 커밋을 기록하고 해당 커밋을 체크아웃해야 한다. 추후 서브모듈로 전환하면 게임 저장소에서 엔진 커밋을 고정할 수 있다.

## .NET 빌드

저장소 루트에서 기존 명령을 사용한다.

```powershell
dotnet build src/UniEngine.csproj -c Release
dotnet build tests/UniEngine.Tests.csproj -c Release
```

두 번째 명령은 테스트 어셈블리를 빌드하며 테스트를 실행하지 않는다. 라이브러리의 출력과 중간 파일은 .artifacts/UniEngine 아래에 생성된다. src 안에 빌드 산출물이나 배포 DLL을 두지 않는다.
