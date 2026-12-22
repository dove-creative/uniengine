# 저장소 패키지

UniEngine이 복원·실행에 사용하는 패키지를 보관한다. 자사 NuGet 패키지는 로컬 피드에서 복원하며, 같은 버전의 패키지는 덮어쓰지 않고 원본 커밋과 SHA-256을 함께 고정한다. 외부 네이티브 라이브러리는 하위 폴더의 프로젝트로 NuGet 패키지를 만들어 같은 로컬 피드에 두고, 출처·빌드 구성은 하위 폴더에 기록한다.

## 외부 네이티브 라이브러리

### Rapier C 바인딩

| 항목 | 값 |
| --- | --- |
| 패키지 | `BlackThunder.Rapier.Native` |
| 버전 | `0.36.1` (C 바인딩 `0.36.1+c.0`) |
| 파일 | [BlackThunder.Rapier.Native.0.36.1.nupkg](BlackThunder.Rapier.Native.0.36.1.nupkg) |
| 원본 커밋 | [475caa3ff4646fd9a796b67d14116256f4962bc7](https://github.com/dimforge/rapier/commit/475caa3ff4646fd9a796b67d14116256f4962bc7) |
| SHA-256 | `DBCF2EADE5C8CE699F97BD40AC533BFCEFDA96ABD0F50CE2C3E944316A37B9FE` |
| 대상 | Windows x64 네이티브 라이브러리(`runtimes/win-x64/native`) |
| 사용처 | Spatial System의 Rapier 연결. 본체가 의존성으로 선언하므로 테스트·예제·소비 프로젝트가 함께 복원한다. |
| 출처·갱신 | [rapier](rapier/README.md) |

## 외부 NuGet 패키지

공개 NuGet 피드에서 복원하는 외부 라이브러리는 이 폴더에 보관하지 않고 사용하는 프로젝트 파일에 버전만 고정한다. 함께 복원되는 의존 패키지도 배포에 포함되므로 라이선스를 같이 적는다.

| 패키지 | 버전 | 라이선스 | 사용처 |
| --- | --- | --- | --- |
| System.Text.Json | 10.0.16 | MIT | 본체의 JSON 변환 |
| Friflo.Engine.ECS | 3.6.0 | MIT | [Friflo 연결 패키지](../friflo/README.md)의 ECS World |
| Friflo.Json.Fliox · Friflo.Json.Fliox.Annotation · Friflo.Json.Burst | 1.0.4 | LGPL-3.0-only | Friflo.Engine.ECS의 의존 패키지 |
| System.ComponentModel.Annotations | 5.0.0 | MIT | Friflo.Json.Fliox의 의존 패키지 |

본체와 Unity 어댑터는 Friflo를 참조하지 않는다. LGPL 라이브러리는 Friflo 연결 패키지를 추가한 프로젝트에만 들어간다.

## 자사 NuGet 패키지 현재 버전

### Blackbox System

| 항목 | 값 |
| --- | --- |
| 패키지 | `BlackThunder.BlackboxSystem` |
| 버전 | `0.2.1` |
| 파일 | [BlackThunder.BlackboxSystem.0.2.1.nupkg](BlackThunder.BlackboxSystem.0.2.1.nupkg) |
| 원본 커밋 | [05eeecbd57c7884b86bcf97e073003a9c94e6fb1](https://github.com/dove-creative/blackbox-system/commit/05eeecbd57c7884b86bcf97e073003a9c94e6fb1) |
| SHA-256 | `0C630206C104C7EA729406A342A16DCB812DB3CD8DEC4034F2A16217DEB43C42` |
| 대상 | `netstandard2.1` |
| 원본 검증 | 2026-11-25 Release 본체·테스트 프로젝트 빌드 성공, 경고·오류 0개 |

### UniTest

| 항목 | 값 |
| --- | --- |
| 패키지 | `BlackThunder.UniTest` |
| 버전 | `0.4.3` |
| 파일 | [BlackThunder.UniTest.0.4.3.nupkg](BlackThunder.UniTest.0.4.3.nupkg) |
| 원본 커밋 | [9abfb0e1dbe455a22304355a56d5be870a430714](https://github.com/dove-creative/unitest/commit/9abfb0e1dbe455a22304355a56d5be870a430714) |
| SHA-256 | `133EEF305C41763F7CF17AC8B8951F50D215254DFE9CEB79BA28EE45DEC5A4CD` |
| 대상 | `netstandard2.1` |
| 원본 검증 | 2026-11-25 Release 본체·테스트 프로젝트 빌드 성공, 경고·오류 0개 |

Blackbox System은 본체에서, UniTest는 테스트 프로젝트에서 사용한다. 두 라이브러리는 런타임 패키지 의존성이 없다. 이번 갱신은 사용자 요청에 따라 빌드와 정적 검사만 수행하며 테스트와 공개 피드 배포는 실행하지 않는다.

## 2026-11-25 갱신 검증

UniTest 0.4.3과 Blackbox System 0.2.1을 빈 캐시에 복원하고 현재 UniEngine 본체·테스트 프로젝트의 Release 빌드를 확인했다. 이전 패키지 제거 후 별도의 빈 캐시에서 다시 복원·빌드했으며, 일반 샘플과 GeoSystem 샘플도 Release 빌드에 성공했다. 경고·오류는 0개이다. 이전 배포본과 이번 결과를 구분하며, 아래 과거 테스트 수치는 이번 갱신의 테스트 실행 결과가 아니다.

## UniTest 작업 지침

2026-11-14에 `dove/harden-lab-public-api` 브랜치에 푸시한 커밋 [e53ef8b](https://github.com/dove-creative/unitest/commit/e53ef8b012f58dc2e851f44498985cb8df772ecd)과 [테스트 작성 워크플로](https://github.com/dove-creative/unitest/blob/e53ef8b012f58dc2e851f44498985cb8df772ecd/docs/Wiki.ko/05.%20Test%20Authoring%20Workflow.md)를 반영했다. 워크플로 6절은 동작 변화 없는 코드 변경의 빌드 검증, 국소적인 동작 변경의 영향 범위 테스트, 여러 모듈·공개 API·빌드 설정·의존성·릴리즈 변경의 전체 테스트를 구분한다. 통합 테스트도 같은 영향 범위 기준을 따른다.

기존 배포본을 덮어쓰지 않기 위해 소비용 패키지 버전을 0.4.2로 부여했다. 원본 프로젝트의 Version은 0.4.0이며, 패키징 시 PackageVersion=0.4.2와 RepositoryCommit을 명시했다. UniEngine은 소스 복제나 외부 ProjectReference 없이 로컬 피드의 컴파일된 패키지만 사용한다.

이번 패키지에는 Lab의 생성 전용 속성, 읽기 전용 메타데이터·후속 노드 공개와 예외 스택 보존 변경이 포함된다. 연속 경로의 후보 정렬과 seed 해시 규칙도 변경되어, 기존과 같은 seed라도 선택 경로는 달라질 수 있다.

## 2026-11-14 갱신 검증

푸시한 UniTest 커밋을 별도 폴더에 추출하여 C# Release 빌드, 일반 테스트 609개, 자체 테스트 51개와 샘플 CLI 검증을 수행했다. 빌드는 경고·오류가 없었고 모든 테스트와 샘플 검증이 통과했다. 다음 명령으로 소비용 패키지를 생성했다.

```powershell
dotnet pack csharp/src/BlackThunder.UniTest/BlackThunder.UniTest.csproj --configuration Release --no-build --no-restore --output artifacts/packages/uniengine-e53ef8b -p:PackageVersion=0.4.2 -p:RepositoryCommit=e53ef8b012f58dc2e851f44498985cb8df772ecd
```

패키지의 ID·버전·원본 커밋, netstandard2.1 DLL과 런타임 의존성 없음을 확인했다. 패키지 안의 DLL SHA-256은 `A171E4FF363E4618B5B80CB70ED65E6D299BE60F46E7618BC4332F8E68DA2AF1`이다.

| 단계 | 결과 |
| --- | --- |
| 현재 작업 폴더의 빈 캐시 복원 | UniTest 0.4.2와 기존 의존성 복원 성공 |
| 현재 작업 폴더의 Release 빌드 | 본체 빌드 성공. 테스트 빌드는 병행 Utilities 네임스페이스 변경과 기존 테스트 using의 불일치로 CS1061 오류 19개 발생 |
| UniEngine e002925의 별도 사본에 0.4.2만 적용 | 별도 빈 캐시 복원과 본체·테스트 Release 빌드 성공, 경고·오류 0개 |
| UniEngine 소비 테스트 | 사용자 요청으로 실행하지 않음 |
| 이전 0.4.1 패키지 제거 후 재검증 | 사용자 요청으로 실행하지 않음 |

빌드한 별도 사본의 기준은 이력 정리 전 커밋 e002925194cc1713d0a34e7e2f277575bbb0556a이며, 소스가 보존된 [현재 대응 커밋](https://github.com/dove-creative/uniengine/commit/639e608fa37ddd2cd2f25e4af92484f0539d8837)으로 연결한다. 이 결과는 현재 작업 폴더에 있는 다른 변경의 검증 결과가 아니다. 사용자가 추가 검증 중단을 요청하여 소비 테스트와 삭제 후 복원·빌드는 수행하지 않았다.

## 2026-11-07 갱신 검증

당시에는 원격 main의 3df16ae 커밋으로 소비용 0.4.1 패키지를 만들었다. 아래 수치는 그 버전의 과거 검증 결과이다.

UniTest의 깨끗한 커밋에서 다음 명령으로 패키지를 생성했다.

```powershell
dotnet pack src/BlackThunder.UniTest/BlackThunder.UniTest.csproj --configuration Release --no-restore --output artifacts/packages/uniengine-3df16ae-verified -p:PackageVersion=0.4.1 -p:RepositoryCommit=3df16ae4785f73f1b15569e99a198b20a7be7e94
```

패키지의 ID·버전·원본 커밋, netstandard2.1 DLL과 런타임 의존성 없음을 확인했다. UniEngine 테스트 출력에 복사된 DLL의 SHA-256도 패키지 안의 DLL과 동일한 `08904DA3F0E281E14D3C5CF807A5B0C43A772B8B305D9E4D187A6ABB4BD82D6F`이다.

| 단계 | 결과 |
| --- | --- |
| 첫 번째 빈 캐시에서 복원 | 로컬 피드의 UniTest 0.4.1과 기존 의존성 복원 성공 |
| 본체 Release 빌드 | 경고 0개·오류 0개 |
| 전체 테스트 | 686개 통과, 실패 0개·건너뜀 0개 |
| 이전 0.4.0 패키지 제거 후 두 번째 빈 캐시에서 복원 | 0.4.1만으로 복원 성공 |
| 제거 후 테스트 프로젝트 Release 빌드 | 본체·테스트 모두 성공, 경고 0개·오류 0개 |

UniEngine 저장소 루트에서 다음 명령을 수행했다. 두 패키지 캐시는 각각 처음 생성한 빈 경로이다.

```powershell
dotnet restore tests/UniEngine.Tests.csproj --packages tests/obj/UniTestUpdate-3df16ae/packages-before-cleanup --no-http-cache
dotnet build src/UniEngine.sln --configuration Release --no-restore -m:1
dotnet test tests/UniEngine.Tests.csproj --configuration Release --no-restore --logger 'trx;LogFileName=UniTest-0.4.1.trx' --results-directory tests/obj/UniTestUpdate-3df16ae
dotnet restore tests/UniEngine.Tests.csproj --packages tests/obj/UniTestUpdate-3df16ae/packages-after-cleanup --no-http-cache
dotnet build tests/UniEngine.Tests.csproj --configuration Release --no-restore -m:1
```

이번 갱신에서는 UniEngine 본체와 테스트의 C# 소스를 변경하지 않았다.

## 자사 NuGet 갱신 절차

1. 해당 프레임워크의 독립 저장소에서 변경과 버전·문서를 갱신하고 솔루션 빌드 및 기존 테스트 전체를 검증한다.
2. 통과한 변경을 커밋하고 해당 커밋에서 Release 패키지를 만든다. `dotnet pack`에 `-p:RepositoryCommit=<원본-SHA>`를 명시한다.
3. 새 버전의 `.nupkg`만 이 폴더로 복사한다. 같은 버전의 파일을 덮어쓰지 않는다.
4. 패키지의 ID·버전·대상 프레임워크·원본 커밋과 SHA-256을 확인하고 이 문서에 기록한다.
5. 사용하는 프로젝트의 패키지 참조를 갱신하고 UniEngine 솔루션을 빌드한다. 본체가 참조하는 패키지를 바꾸면 [샘플 안내](../samples/README.md)에 따라 샘플의 잠금 파일도 다시 만든다.
6. 비어 있는 임시 패키지 캐시에서도 로컬 피드로 복원·빌드되는지 확인한다.
7. 모든 프로젝트가 새 버전을 참조하는지 확인하고, 같은 패키지의 이전 버전 `.nupkg`를 삭제한다. 삭제 후에도 로컬 피드 복원·빌드가 통과하는지 확인한다.
8. 새 패키지·이전 패키지 삭제·참조·출처 문서를 함께 커밋한다.

루트 `NuGet.config`가 자사 NuGet 패키지를 이 로컬 피드에 연결하므로 프레임워크 개발 저장소가 없어도 복원할 수 있다. 이 폴더에서는 검증된 자사 패키지와 외부 네이티브 라이브러리 패키지만 버전 관리한다. 샘플의 외부 패키지는 보관하지 않고 nuget.org에서 잠금 파일로 고정하여 복원한다. 일반 NuGet 복원 캐시와 임시 빌드 산출물은 추가하지 않는다. 자사 NuGet 패키지는 공개 피드에 게시하지 않는다.
