# Direct Mapping의 Unity 연결

Unity 연결은 씬에 이미 있는 오브젝트에 컴포넌트를 붙여, space가 정한 메시와 텍스처를 넣어 주는 기능이다. space에 텍스처와 모델을 만들어 잇는 방법은 본체의 Direct Mapping 문서에 있다.

## 목차

1. 구성
2. 씬 준비하기
3. 연결하기
4. 파일 찾기
5. 메시 합치기
6. 단계별로 보여 주기
7. 머티리얼
8. 바뀔 때
9. 포함하지 않는 것

## 1. 구성

```text
DirectMappingSpace                 텍스처와 모델을 id로 가지고 있음
      ▲ 코드로 연결
      │
창 오브젝트                        벽 오브젝트
├─ MeshFilter                      ├─ MeshFilter
├─ MeshRenderer                    ├─ MeshRenderer
└─ DirectMeshProvider              └─ DirectTextureProvider
```

| 타입 | 하는 일 |
| --- | --- |
| DirectMeshProvider | 고른 모델을 메시 하나로 합쳐 MeshFilter에 넣고, 부분마다 머티리얼을 MeshRenderer에 넣는다. |
| DirectTextureProvider | 고른 텍스처의 머티리얼을 Renderer에 넣는다. 메시는 건드리지 않으므로 벽이나 노면처럼 코드가 만든 메시에 쓴다. |
| DirectMappingAssets | 경로를 메시와 머티리얼로 바꾼다. 같은 것을 보여 주는 오브젝트끼리 함께 쓰게 한다. |
| IAssetFinder | 경로에 맞는 프리팹과 그림을 찾는다. ResourcesAssetFinder는 Resources 폴더에서 찾는다. |

네임스페이스는 BlackThunder.UniEngine.DirectMapping.Unity이다. 연결부는 오브젝트를 새로 만들지 않는다.

## 2. 씬 준비하기

보여 줄 오브젝트에 컴포넌트를 붙이고 Id에 창 종류나 벽돌 종류의 id를 적는다. 번호와 id는 씬에 저장된다.

번호는 컴포넌트를 붙일 때 무작위로 정해진다. 오브젝트를 옮기거나 순서를 바꿔도 번호가 그대로이므로 같은 창이 나온다.

오브젝트를 복제하면 번호도 복제되어 같은 창이 나온다. 메뉴의 Tools > UniEngine > Direct Mapping > Renew Duplicate Numbers를 고르면, 열린 씬에서 id와 번호가 모두 같은 것 중 첫 오브젝트는 그대로 두고 나머지에 새 번호를 준다.

## 3. 연결하기

```csharp
using System.Collections.Generic;
using System.Linq;
using BlackThunder.UniEngine.DirectMapping;
using BlackThunder.UniEngine.DirectMapping.Unity;
using UnityEngine;

public class House : MonoBehaviour
{
    [SerializeField] private TextAsset[] _files; // All JSON files in the folder of the space
    [SerializeField] private Material _template;

    private DirectMappingSpace _space;
    private DirectMappingAssets _assets;


    private void Start()
    {
        _space = DirectMappingSpace.Open(_files.ToDictionary(each => each.name, each => each.text));

        _assets = new DirectMappingAssets(new ResourcesAssetFinder(), _template,
            new Dictionary<string, string> { ["color"] = "_BaseMap", ["normal"] = "_BumpMap" });
        foreach (var each in GetComponentsInChildren<DirectProvider>()) each.Connect(_space, _assets);
    }

    private void OnDestroy()
    {
        _space.Dispose();
        _assets.Dispose();
    }
}
```

space의 폴더를 Assets 안에 두고, 그 안의 JSON 파일을 모두 Files에 넣는다. 파일의 순서는 상관없다. space.dmap은 Unity가 글로 읽지 않으므로 넣을 수 없고, 넣지 않아도 결과는 같다. 에디터나 PC용 프로그램에서는 DirectMappingSpace.Open에 폴더의 경로를 넘겨 바로 열 수도 있다.

Connect는 space에 그 id가 있으면 참을 반환하고, 없거나 종류가 다르면 경고를 남기고 거짓을 반환한다. 거짓이면 오브젝트는 바뀌지 않는다.

Disconnect를 부르거나 space 또는 물어본 객체를 폐기하면, 오브젝트는 연결하기 전의 메시와 머티리얼로 돌아간다. DirectMappingAssets는 연결을 모두 끊은 뒤에 폐기한다. 위의 예처럼 space를 먼저 폐기하면 된다.

## 4. 파일 찾기

ResourcesAssetFinder는 Resources 폴더를 기준으로 경로를 읽는다. 그래서 편집기에서 고르는 그림과 모델의 폴더도 Resources로 정한다. 확장자는 있어도 되고 없어도 된다.

| 경로 | 찾는 것 |
| --- | --- |
| windows/window.fbx | Resources/windows/window 전체 |
| windows/window.fbx#glass | 그 안에서 이름이 glass인 오브젝트와 그 아래 |

다른 곳에서 찾으려면 IAssetFinder를 구현한다. 찾지 못하면 null을 반환하며, 그 부분만 비워 두고 경로마다 한 번 경고를 남긴다. 다른 사람의 파일에는 어떤 경로든 적혀 있을 수 있으므로, 누구에게나 보여도 되는 곳에서만 찾는다.

## 5. 메시 합치기

창틀과 유리처럼 여러 부분으로 된 모델은 메시 하나로 합치고, 부분마다 서브메시를 나눈다. 합친 메시는 한 번만 만들어 같은 창끼리 함께 쓴다.

- 합치려면 모델 파일의 가져오기 설정에서 Read/Write를 켜야 한다. Unity는 기본으로 꺼 둔다. 꺼져 있으면 그 메시를 빼고 경고를 남긴다.
- 메시 하나로 된 모델이 파일의 원점에 회전과 크기 변화 없이 놓여 있으면, 합치지 않고 원래 메시를 쓴다. 이때는 Read/Write가 필요 없다.
- 부분은 파일 안에서의 위치, 회전, 크기를 따른다. 파일의 맨 위 오브젝트가 가진 회전과 크기는 따르고 위치는 무시한다.
- 꺼 둔 오브젝트와 렌더러는 넣지 않는다. SkinnedMeshRenderer는 다루지 않는다.
- Unity는 부분의 이름이 `_LOD0`, `_LOD1`처럼 끝나는 파일을 LODGroup으로 가져온다. 이런 파일은 가장 가까운 단계의 메시만 넣는다. 모든 단계를 합치면 겹쳐 보이기 때문이다. 먼 단계는 `windows/window.fbx#window_LOD1`처럼 그 부분의 이름으로 가리킨다.

유리만 따로 움직이거나 클릭해야 하면 오브젝트를 나누고, 각각에 창틀과 유리의 id를 적는다.

## 6. 단계별로 보여 주기

거리를 재서 단계를 바꾸는 일은 Unity의 LODGroup이 한다. 단계마다 오브젝트를 두고, 컴포넌트의 Level에 그 단계를 적는다. 번호와 id는 모두 같게 한다.

```text
창                 LODGroup
├─ 가까운 모습     MeshFilter, MeshRenderer, DirectMeshProvider     Number 17, Level 0
└─ 먼 모습         MeshFilter, MeshRenderer, DirectMeshProvider     Number 17, Level 1
```

- 가까운 모습의 오브젝트를 복제하고 Level만 바꾸면 번호와 id가 같다. LODGroup의 단계마다 맞는 렌더러를 넣는다.
- Renew Duplicate Numbers는 한 LODGroup 아래에서 id와 번호가 같고 Level만 다른 것을 한 자리로 보고, 새 번호도 함께 준다.
- DirectTextureProvider도 같은 방법으로 쓴다. Level을 적지 않으면 0이다.

## 7. 머티리얼

머티리얼은 template을 복사하여 만든다. 셰이더와, 텍스처 말고 다른 값은 모두 template을 따른다. 노멀 맵처럼 셰이더 키워드가 필요한 기능은 template에서 켜 둔다.

properties는 텍스처의 역할마다 셰이더의 어느 프로퍼티에 넣을지 정한다. 여기에 없는 역할은 쓰지 않는다.

| 셰이더 | color | normal |
| --- | --- | --- |
| Universal Render Pipeline의 Lit | `_BaseMap` | `_BumpMap` |
| Built-in의 Standard | `_MainTex` | `_BumpMap` |

텍스처가 정해지지 않은 부분은 파일에 있던 머티리얼을 쓴다. 투명한 유리처럼 셰이더가 달라야 하는 부분은 텍스처를 정하지 않고 파일의 머티리얼로 둔다.

DirectTextureProvider의 Is Real Length는 메시의 UV가 실제 길이인지를 뜻한다. 켜져 있으면 그림이 자기 실제 크기만큼을 덮고, 꺼져 있으면 UV를 그대로 쓴다.

## 8. 바뀔 때

Weight나 텍스처를 바꾸면 그 프레임의 LateUpdate에서 한 번에 반영한다. 한 프레임에 여러 번 바꿔도 한 번만 다시 넣으며, 결과가 같은 오브젝트는 건드리지 않는다. Number나 Level을 바꾸면 바로 바뀐다.

## 9. 포함하지 않는 것

- LODGroup과 단계마다의 오브젝트를 만들기. 씬에 있는 것을 쓴다.
- 인스펙터에서 id를 이름으로 고르는 목록
- 재생하지 않는 동안 씬에 미리 보여 주기
- 텍스처와 모델을 선으로 잇는 편집 창
- 그래픽 없이 실행하는 서버에서 보여 주기. 셰이더 정보가 없어 DirectMappingAssets를 만들 수 없으므로, 서버에서는 space에 직접 요청한다.
- 프레임을 나누어 천천히 불러오기. IAssetFinder는 바로 답해야 하므로, 필요한 에셋은 Connect 전에 불러 둔다.
