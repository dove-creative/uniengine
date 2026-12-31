# Infrastructure

상위 계층이 공통으로 사용하는 설정·수학·값 표현·글 읽기·진단 기능과 외부 엔진을 감싼 공간 시스템을 제공하는 기반 계층이다.

## 목차

- 소개
- 구성과 역할
- 대표 흐름
- 상세 문서

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 애플리케이션 경로, 수학 계산, 공간 값, 표시·직렬화, 예외 처리와 로그, 문장으로 된 글 읽기, 외부 엔진을 감싼 2D·3D 공간 시스템을 제공한다. |
| 목적 | 각 도메인 기능이 실행 기반과 진단 도구를 반복해서 구성하지 않게 한다. |
| 구현 | 값 표현과 공통 서비스를 분리하고 필요한 모듈이 서로의 결과를 사용하게 한다. |

## 구성과 역할

Configuration·Math·VectorFunctions는 같은 레벨이다. Configuration은 데이터 저장 위치를 결정하고 Math는 비교·보정, VectorFunctions는 매개변수에 따른 위치 계산을 제공한다. 세 모듈은 서로 의존하지 않으며 수학 타입은 BlackThunder.UniEngine.Mathematics 네임스페이스에 속한다.

다음 레벨의 Objects는 좌표·자세를 값으로 표현하고 Transform의 Is가 Math를 사용하여 위치와 회전을 비교한다. 같은 레벨의 Simplex는 점·선분·삼각형을 찾는 검색 엔진이며 Math만 사용한다. Utilities는 값의 표시와 직렬화를 맡는다. 이 기반 위에서 Log가 기록을 저장하며 ExceptionHandler는 애플리케이션의 예외 처리 방침을 연결한다. Sentences는 짧은 문장으로 된 언어의 글을 낱말로 나누어 읽으며 다른 모듈을 사용하지 않는다. 언어의 낱말과 문장의 뜻은 그 언어를 가진 서비스가 정한다.

Spatial System은 이미 검증된 외부 엔진을 UniEngine에 맞게 감싸, 공간 시스템의 기능을 일관된 방법으로 제공하는 공통 래퍼이다. 현재 구현은 충돌 기능을 제공하는 CollisionSpace 2D·3D와 Unity·Rapier·Simplex 연결, 강체와 중력을 더한 PhysicalSpace2D와 Rapier 연결이다. Simplex는 UniEngine이 만든 엔진이지만 다른 외부 엔진과 같은 방법으로 연결한다. 공간마다 독립 월드를 소유하며 형상 생성·Update·레이어 정책·질의·접촉 및 Trigger·Disposed를 제공한다. 공통 핸들은 C# 대리자로 외부 객체에 접근하며 실제 계산은 외부 엔진이 담당한다. PhysicalSpace와 공개 강체 기능은 미구현으로 남긴다.

데이터의 의미와 객체 수명은 소비자가 정한다. Infrastructure는 위치·표현·진단을 제공하며 도메인 객체의 활동을 소유하지 않는다.

Selection System은 Spatial의 ColliderHandle을 직접 선택 집합으로 관리한다. 같은 Subject의 다른 Collider는 별개 대상이며 Spatial에서 Selection으로의 역방향 타입 참조는 없다. 충돌·Snap의 위치 제네릭 계약은 Spatial이 소유한다.

## 대표 흐름

1. 애플리케이션이 Configuration으로 저장 위치를 준비하고 Log의 출력기를 설정한다.
2. 각 모듈은 값 형식으로 데이터를 전달하고 Utilities로 표시·저장 표현을 만든다.
3. 진단 메시지는 Log로 기록하고 처리하지 못한 예외는 ExceptionHandler에 보고한다.

숫자·시간 표시는 문화권에 영향받지 않는 형식을 사용한다. 각도 기준은 [수학 기준](../../01.%20Concepts/05.%20규칙.md#2-수학)의 도 단위이다. 근사 비교와 예외 처리도 같은 기준을 따른다.

## 상세 문서

| 모듈 | 설명 대상 |
| --- | --- |
| [Configuration](01-M.1-Configuration/README.md) | 애플리케이션 데이터 경로 |
| [Math](01-MT.1-Math/README.md) | 수치·벡터·회전의 비교와 보정 |
| [VectorFunctions](01-MT.2-VectorFunctions/README.md) | 직선·이차 베지어 위치 함수 |
| [Objects](02-O.1-Objects/README.md) | Vector2Int·Vector3Int·Transform2D·Transform3D |
| [Simplex](02-T.1-Simplex/README.md) | 점·선분·삼각형의 반경·상자·광선 검색과 삼각형끼리의 통과 계산 |
| [Utilities](03-M.1-Utilities/README.md) | 표시와 JSON 변환 |
| [Exception Handler](03-M.2-ExceptionHandler/README.md) | 공통 예외 보고 |
| [Log System](03-M.3-LogSystem/README.md) | 메시지 출력과 파일 기록 |
| [Sentences](03-M.4-Sentences/README.md) | 문장으로 된 언어의 글을 읽고 잘못된 자리를 알리는 기반 |
| [Spatial System](04-T.1-SpatialSystem/README.md) | CollisionSpace의 생성·Update·공유 Ray·Pointer 질의·알림·수명과 Unity·Rapier·Simplex 연결, 2D 강체와 물리 진행 |
| [Selection System](04-T.2-SelectionSystem/README.md) | Collider 직접 선택·독립 선택 집합, 공유 질의의 수명과 재선택, 사각형 일괄 선택 |
