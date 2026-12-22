# UniEngine Friflo 연결

GeoSystem의 ECS World를 Friflo.Engine.ECS로 구현한 UniEngine의 선택 패키지이다.

| 항목 | 내용 |
| --- | --- |
| 개요 | Unity 밖에서 쓰는 ECS World인 GeoAgencyFriflo를 제공한다. |
| 목적 | ECS World를 쓰지 않는 프로젝트가 Friflo와 그 의존 라이브러리를 함께 배포하지 않게 한다. |
| 구현 | 본체 BlackThunder.UniEngine의 공개 API만 사용하는 별도 어셈블리 BlackThunder.UniEngine.Friflo이다. |

## 연결

.NET 프로젝트에 이 패키지를 추가하면 본체와 Friflo.Engine.ECS가 함께 복원된다. 본체와 같은 버전 번호를 사용한다.

```csharp
using BlackThunder.GeoSystem.World.Friflo;

using var world = new GeoAgencyFriflo();
```

Unity에서는 이 패키지 대신 Unity 어댑터 패키지의 GeoAgencyUnity를 사용한다.

## 라이선스

이 패키지의 코드는 MIT 라이선스를 따른다. 함께 복원되는 라이브러리의 라이선스는 다음과 같다.

| 패키지 | 버전 | 라이선스 |
| --- | --- | --- |
| Friflo.Engine.ECS | 3.6.0 | MIT |
| Friflo.Json.Fliox | 1.0.4 | LGPL-3.0-only |
| Friflo.Json.Fliox.Annotation | 1.0.4 | LGPL-3.0-only |
| Friflo.Json.Burst | 1.0.4 | LGPL-3.0-only |
| System.ComponentModel.Annotations | 5.0.0 | MIT |

프로그램을 배포할 때는 LGPL 라이브러리를 사용했다는 고지와 라이선스 전문을 함께 넣고, 사용자가 그 라이브러리를 바꿔 쓸 수 있게 한다. DLL을 따로 두는 배포에서는 파일을 바꿀 수 있지만, 하나로 합치거나 네이티브 코드로 바꾸는 배포에서는 이 조건을 따로 확인한다.
