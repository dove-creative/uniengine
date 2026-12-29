# PropertyBagJsonConverter

PropertyBag의 내용을 JSON 객체 하나로 쓰고, 같은 형식의 값으로 되돌리는 변환기이다.

## 목차

- 역할과 구성
- 값의 표기
- 참조의 저장과 복원
- 설계 기준과 고려사항

## 역할과 구성

- 책임: PropertyBag을 저장하는 기능들이 같은 규칙으로 값을 읽고 쓰게 한다.
- 보유 정보: 값의 id를 구하는 함수와 id로 값을 찾는 함수이다. 두 함수는 한 쌍이며 생략할 수 있다.
- 제공 서비스: JsonSerializerOptions에 등록하면 PropertyBag과 이를 담은 데이터를 System.Text.Json으로 읽고 쓴다.

등록한 옵션에서만 동작하며, PropertyBag이 메모리에서 받아들이는 키와 값은 제한하지 않는다.

## 값의 표기

| 값 | JSON | 읽을 때의 형식 |
| --- | --- | --- |
| 문자열·참거짓·null | 그대로 | string·bool·null |
| int | `2` | int |
| float | `0.5`, `2.0` | float |
| 그 밖의 모든 값 | `{ "Id": "fox" }` | id로 찾은 값 |

JSON에는 숫자의 종류가 하나뿐이므로 float에는 항상 소수점이나 지수를 적어 int와 구별한다. 참조를 문자열로 적지 않고 객체로 감싸는 것도 일반 문자열과 구별하기 위해서이다.

## 참조의 저장과 복원

```csharp
var options = new JsonSerializerOptions();
options.Converters.Add(new PropertyBagJsonConverter(
    getId: value => characters.GetId(value),
    find: id => characters.Find(id)));
```

1. 쓸 때 그대로 적을 수 없는 값을 만나면 getId로 id를 구해 적는다.
2. 읽을 때 그 id를 find에 넘겨 받은 값을 넣는다. 따라서 찾을 대상은 읽기 전에 준비되어 있어야 한다.

long·double·열거형·구조체도 그대로 적을 수 없는 값이므로 getId에 묻는다.

## 설계 기준과 고려사항

- 저장할 수 없는 값은 빼지 않고 JsonException으로 거부하며, 어느 이름의 값인지 알린다. 문자열이 아닌 키, id가 없는 값, 유한하지 않은 숫자가 이에 해당한다.
- 읽을 때도 겹친 이름, 배열, int나 float의 범위를 넘는 숫자, 'Id' 말고 다른 것이 있는 객체, 찾지 못한 id를 거부한다.
- 한 PropertyBag을 여러 객체가 함께 쓰는 관계는 기록하지 않는다. 그 관계는 PropertyBag을 가진 쪽의 형식이 정한다.
