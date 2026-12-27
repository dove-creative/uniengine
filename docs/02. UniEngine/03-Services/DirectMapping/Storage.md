# Direct Mapping 저장 형식

Direct Mapping의 저장 형식은 space 하나를 JSON 파일이 모인 폴더 하나로 적는 방법이다. 객체는 고유 id로 서로를 가리킨다.

## 목차

- 폴더의 모양
- space.dmap
- 객체를 적는 파일
- 객체마다 적는 값
- 저장할 때
- 다른 space로 옮기는 JSON
- 깨진 파일
- 저장하지 않는 것
- 주의할 경우

## 폴더의 모양

```text
동네/
├─ space.dmap      space 자신의 것
├─ 재료.json       객체
└─ 집 A.json       객체
```

- 폴더 바로 아래에 있는 JSON 파일과 space.dmap을 읽는다. 하위 폴더와 다른 종류의 파일은 보지 않는다.
- 파일의 이름은 확장자를 뺀 것이며, 대소문자만 다른 이름은 같은 것으로 본다.
- space.dmap이 없어도 열 수 있다. 이때는 그림과 모델이 같은 폴더에 있는 것으로 본다.

## space.dmap

이 파일도 내용은 JSON이다. 확장자가 따로 있어, 파일을 두 번 클릭하면 space 전체를 여는 편집기를 만들 수 있다.

```json
{
  "Version": 1,
  "Assets": "../Assets",
  "Editor": {}
}
```

| 값 | 설명 |
| --- | --- |
| Version | 형식의 번호 |
| Assets | space의 폴더에서 그림과 모델이 있는 폴더로 가는 경로이다. 적지 않으면 같은 폴더이다. 드라이브가 다르면 전체 경로를 적는다. |
| Editor | 노드를 놓은 자리처럼 편집기가 적어 두는 것이다. 본체는 내용을 보지 않고 그대로 보관하며, 없으면 적지 않는다. |

## 객체를 적는 파일

객체를 종류마다 목록으로 모으고 id의 순서로 적는다. 무엇을 거쳐 왔든 내용이 같으면 같은 글이 되게 하기 위해서이다. 읽을 때는 순서를 따지지 않는다. 아래는 재료를 다른 파일에 둔 집이다.

```json
{
  "Version": 1,
  "Textures": [],
  "SubjectTextures": [],
  "Models": [
    { "Id": "3f2504e0-4f89-41d3-9a0c-0305e82c3301", "Name": "창틀", "ModelPath": "window.fbx#frame",
      "TextureStream": "0f8fad5b-d9cb-469f-a165-70867728950e" },
    { "Id": "9b2d8a4c-1c5e-4b0f-8a77-52f0d6a1c9e2", "Name": "유리", "ModelPath": "window.fbx#glass",
      "TextureStream": "7c9e6679-7425-40de-944b-e07fc1f90ae7" },
    { "Id": "e4eaaaf2-d142-41b3-b2f8-8a1f1c0d6f27", "Name": "간단한 창", "ModelPath": "window_far.fbx",
      "TextureStream": "7c9e6679-7425-40de-944b-e07fc1f90ae7" }
  ],
  "SubjectModels": [
    { "Id": "c56a4180-65aa-42ec-a945-5fd21dec0538", "Name": "창", "Seed": 5,
      "Streams": [
        { "Id": "3f2504e0-4f89-41d3-9a0c-0305e82c3301", "Key": "3f2504e0-4f89-41d3-9a0c-0305e82c3301" },
        { "Id": "9b2d8a4c-1c5e-4b0f-8a77-52f0d6a1c9e2", "Key": "9b2d8a4c-1c5e-4b0f-8a77-52f0d6a1c9e2" }
      ] }
  ],
  "LodModels": [
    { "Id": "7d444840-9dc0-41d1-b245-5ffdce74fad2", "Name": "창의 단계",
      "Levels": [
        { "Level": 0, "Id": "c56a4180-65aa-42ec-a945-5fd21dec0538" },
        { "Level": 1, "Id": "e4eaaaf2-d142-41b3-b2f8-8a1f1c0d6f27" }
      ] }
  ]
}
```

다른 파일에 있는 객체를 가리킬 때도 id만 적는다. 어느 파일에 있는지는 적지 않으므로, 재료를 다른 파일로 옮겨도 그것을 쓰는 파일은 바뀌지 않는다.

Version은 형식의 번호이다. 이미 퍼진 파일은 고칠 수 없으므로, 형식이나 고르는 방법이 바뀌면 번호를 올려 구분한다.

## 객체마다 적는 값

모든 객체는 Id와 Name을 가진다. 적지 않은 목록은 비어 있는 것으로 읽으며, LodTextures와 LodModels는 있을 때만 적는다.

| 목록 | 적는 값 |
| --- | --- |
| Textures | Source: 역할마다의 경로인 TypeTextures와 그림의 Size |
| SubjectTextures | Seed, Streams |
| Models | ModelPath, 자기 텍스처인 Texture, 연결한 TextureStream의 id |
| SubjectModels | Seed, Streams, 덮는 텍스처인 TextureOverride의 id |
| LodTextures | Levels |
| LodModels | Levels |

Texture, TextureStream, TextureOverride는 있을 때만 적는다. Streams에는 후보마다 다음을 적는다.

| 값 | 설명 |
| --- | --- |
| Id | 후보의 id |
| Key | 고를 때 쓰는 값이다. 묶음에 넣을 때의 id이며, 나중에 후보의 id를 바꿔도 그대로이다. 적지 않으면 Id와 같다. |
| Weight | 묶음에 Weight가 있을 때만 적는다. |

Levels에는 넣은 단계마다 다음을 적으며, 가까운 단계부터 적는다. 비워 둔 단계는 적지 않는다.

| 값 | 설명 |
| --- | --- |
| Level | 단계의 수이다. 0이 가장 가깝다. |
| Id | 그 단계에 쓰는 것의 id |

## 저장할 때

- 내용이 바뀐 파일만 쓴다. space에서 없앤 파일은 폴더에서도 지운다.
- 쓰거나 지울 파일이 마지막으로 읽거나 쓴 내용과 다르면 다른 프로그램이 바꾼 것이다. 이때는 IOException이며, 하나도 쓰지 않는다.
- 다른 폴더에 저장하면 그때부터 그 폴더가 space의 것이다. 이미 JSON 파일이 있는 폴더에는 저장하지 않는다. 그림과 모델은 옮기지 않고, 원래 있던 곳을 가리키도록 Assets만 고친다.

## 다른 space로 옮기는 JSON

객체를 적는 파일과 모양이 같다. 고른 객체와, 어느 파일에 있든 그 아래에 연결된 것을 모두 적는다.

- 불러올 때 JSON에 없는 id를 가리키면 그 space에 있는 것을 쓴다.
- 이미 있는 id가 있으면 [겹친 id](README.md#겹친-id)의 규칙을 따른다.

## 깨진 파일

다음 경우는 ArgumentException이다. 열 때는 space를 만들지 않고, 불러올 때는 space를 바꾸지 않는다. 예외에는 문제가 있는 파일의 이름과 객체의 이름, id를 적는다.

- JSON이 아니거나, 필요한 값이 없거나, 모르는 값이나 같은 값이 두 번 있다.
- 읽을 수 없는 Version이다.
- id가 비었거나 한 파일의 두 객체가 같은 id를 가진다. 한 묶음에 Key가 같은 후보가 있다.
- 어디에도 없는 id를 가리키거나, 텍스처가 올 자리에서 모델을 가리킨다.
- 연결이 자기 자신에게 돌아온다.
- 경로가 비었거나, 크기나 Weight가 쓸 수 없는 값이거나, Weight를 일부에만 적었다.
- Level이 0보다 작거나, 한 객체의 Levels에 같은 Level이나 같은 Id가 두 번 있다.

두 파일에 같은 id가 있으면 ArgumentException의 일종인 SameIdException이며, 두 파일의 이름을 알린다.

## 저장하지 않는 것

- 그림과 모델 파일의 내용
- 구독과 고른 결과
- 자리의 번호와 위치

## 주의할 경우

- 다른 사람이 만든 파일의 경로와 Assets는 어디든 가리킬 수 있다. Direct Mapping은 경로를 그대로 전달하므로, 열어도 되는 곳인지는 앱이 확인한다.
- 읽은 뒤 넣기 전에 space가 바뀌어 새로 겹치는 id가 생기면 InvalidOperationException이다. 다시 읽어서 묻는다.
- 재료의 id를 바꾸면 같은 space의 파일은 다음에 저장할 때 새 id로 적힌다. 씬이나 다른 앱에 적어 둔 이전 id는 바뀌지 않는다.
