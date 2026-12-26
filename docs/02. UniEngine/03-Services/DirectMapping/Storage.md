# Direct Mapping 저장 형식

Direct Mapping의 저장 형식은 내보내는 객체와 그 연결을 적는 JSON이다. 객체는 고유 id로 서로를 가리킨다.

## 목차

- 파일의 모양
- 객체마다 적는 값
- 나누어 저장하기
- 깨진 파일
- 저장하지 않는 것
- 주의할 경우

## 파일의 모양

객체를 종류마다 목록으로 모은다. 목록 안의 순서와 관계없이 읽는다. 아래는 재료를 나누어 저장한 건물 파일이다.

```json
{
  "Version": 1,
  "Shared": [
    { "Id": "0f8fad5b-d9cb-469f-a165-70867728950e", "Name": "강철" },
    { "Id": "7c9e6679-7425-40de-944b-e07fc1f90ae7", "Name": "유리 종류" }
  ],
  "Textures": [],
  "SubjectTextures": [],
  "Models": [
    { "Id": "3f2504e0-4f89-41d3-9a0c-0305e82c3301", "Name": "창틀", "ModelPath": "window.fbx#frame",
      "TextureStream": "0f8fad5b-d9cb-469f-a165-70867728950e" },
    { "Id": "9b2d8a4c-1c5e-4b0f-8a77-52f0d6a1c9e2", "Name": "유리", "ModelPath": "window.fbx#glass",
      "TextureStream": "7c9e6679-7425-40de-944b-e07fc1f90ae7" }
  ],
  "SubjectModels": [
    { "Id": "c56a4180-65aa-42ec-a945-5fd21dec0538", "Name": "창", "Seed": 5,
      "Streams": [
        { "Id": "3f2504e0-4f89-41d3-9a0c-0305e82c3301", "Key": "3f2504e0-4f89-41d3-9a0c-0305e82c3301" },
        { "Id": "9b2d8a4c-1c5e-4b0f-8a77-52f0d6a1c9e2", "Key": "9b2d8a4c-1c5e-4b0f-8a77-52f0d6a1c9e2" }
      ] }
  ]
}
```

Version은 형식의 번호이다. 이미 퍼진 파일은 고칠 수 없으므로, 형식이나 고르는 방법이 바뀌면 번호를 올려 구분한다.

## 객체마다 적는 값

모든 객체는 Id와 Name을 가진다.

| 목록 | 적는 값 |
| --- | --- |
| Shared | 없음. 내용은 다른 파일에 있다. |
| Textures | Source: 역할마다의 경로인 TypeTextures와 그림의 Size |
| SubjectTextures | Seed, Streams |
| Models | ModelPath, 자기 텍스처인 Texture, 연결한 TextureStream의 id |
| SubjectModels | Seed, Streams, 덮는 텍스처인 TextureOverride의 id |

Texture, TextureStream, TextureOverride는 있을 때만 적는다. Streams에는 후보마다 다음을 적는다.

| 값 | 설명 |
| --- | --- |
| Id | 후보의 id |
| Key | 고를 때 쓰는 값이다. 묶음에 넣을 때의 id이며, 나중에 후보의 id를 바꿔도 그대로이다. 적지 않으면 Id와 같다. |
| Weight | 묶음에 Weight가 있을 때만 적는다. |

## 나누어 저장하기

- 저장할 객체를 넘기면 그 객체와, 그 아래에 연결된 것을 모두 적는다.
- 함께 쓰는 재료로 넘긴 객체는 Shared에 id와 이름만 적고, 그 아래에 연결된 것은 적지 않는다. 실제로 쓰지 않는 재료는 적지 않는다.
- Shared에 적힌 재료는 불러오는 space에 먼저 있어야 한다. 그래서 재료 파일을 먼저 불러온다.
- 파일에 내용이 적힌 객체의 id가 space에 이미 있으면 [겹친 id](README.md#겹친-id)의 규칙을 따른다.

## 깨진 파일

다음 경우는 파일을 읽을 때 ArgumentException이며, space는 바뀌지 않는다. 예외에는 문제가 있는 객체의 이름과 id를 적는다.

- JSON이 아니거나, 필요한 값이 없거나, 모르는 값이나 같은 값이 두 번 있다.
- 읽을 수 없는 Version이다.
- id가 비었거나 두 객체의 id가 같다. 한 묶음에 Key가 같은 후보가 있다.
- 파일과 Shared에 없는 id를 가리키거나, 텍스처가 올 자리에서 모델을 가리킨다.
- 연결이 자기 자신에게 돌아온다.
- 경로가 비었거나, 크기나 Weight가 쓸 수 없는 값이거나, Weight를 일부에만 적었다.

Shared에 적힌 재료가 space에 없는 경우도 ArgumentException이며, 빠진 재료의 이름과 id를 모두 알린다.

## 저장하지 않는 것

- 그림과 모델 파일의 내용
- 구독과 고른 결과
- 자리의 번호와 위치

## 주의할 경우

- 다른 사람이 만든 파일의 경로는 어디든 가리킬 수 있다. Direct Mapping은 경로를 그대로 전달하므로, 열어도 되는 경로인지는 앱이 확인한다.
- 파일을 읽은 뒤 넣기 전에 space가 바뀌어 새로 겹치는 id가 생기면 InvalidOperationException이다. 다시 읽어서 묻는다.
- 재료의 id를 바꾸면 이전 id를 적은 건물 파일은 그 재료를 찾지 못한다. 건물을 불러온 상태에서 재료의 id를 바꾸고 모두 다시 저장한다.
