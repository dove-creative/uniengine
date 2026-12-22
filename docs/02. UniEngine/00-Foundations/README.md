# Foundations

UniEngine의 실행 기능과 개발·검증·운영을 지원하며 별도 패키지로 제공하는 기반 프레임워크 계층이다.

## 목차

- 소개
- 연결 구조
- 상세 문서

## 소개

| 항목 | 설명 |
| --- | --- |
| 개요 | 실행 흐름 추적, 상태·동작 검증, 여러 시스템이 함께 쓰는 ECS 등 공통 기반 기능을 다룬다. |
| 목적 | 본체와 테스트가 필요한 기반 기능을 독립된 패키지로 이용하게 한다. |
| 구현 | 본체와 선택 패키지, 테스트가 각각 필요한 외부 프레임워크의 컴파일된 패키지를 참조한다. |

## 연결 구조

Blackbox System은 본체에서 실행 흐름 추적을 지원한다. UniTest는 테스트 프로젝트에서 상태 전이를 구성하고 검증한다. 테스트는 본체를 참조하며 본체에 테스트 의존성을 추가하지 않는다.

Friflo.Engine.ECS는 외부 오픈소스 ECS 라이브러리이다. GeoSystem의 우리쪽 Agency가 이 라이브러리로 ECS World를 구현한다. ECS World와 그 위의 구성은 GeoSystem이 소유한다.

이 라이브러리의 라이선스는 MIT이지만, 함께 필요한 Friflo.Json 라이브러리 세 개는 LGPL-3.0-only이다. 그래서 본체는 Friflo를 참조하지 않고, 우리쪽 Agency를 별도 패키지인 [Friflo 연결](../../../friflo/README.md)로 제공한다. ECS World를 쓰지 않거나 Unity ECS로 쓰는 프로젝트에는 Friflo가 들어가지 않는다. ECS World의 구성은 [GeoSystem의 World 구조](../03-Services/GeoSystem/World/01.%20Structure.md)를 따른다.

프레임워크 자체의 객체 설계는 원본 저장소가 소유한다. UniEngine은 검증된 배포본을 소비하며 채택 버전과 출처는 패키지 문서에서 관리한다.

## 상세 문서

| 프레임워크 | 역할 | 연결 |
| --- | --- | --- |
| [Blackbox System](BlackboxSystem.md) | 실행 흐름 추적 | 본체의 NuGet 참조 |
| [UniTest](UniTest.md) | 상태·동작 검증 | 단일 테스트 프로젝트의 NuGet 참조 |
| [Friflo.Engine.ECS](https://github.com/friflo/Friflo.Engine.ECS) | ECS 라이브러리 | Friflo 연결 패키지의 NuGet 참조 |
