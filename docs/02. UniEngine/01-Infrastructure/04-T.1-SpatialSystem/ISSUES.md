# Spatial System 이슈 기록

Spatial System에서 아직 확인하지 못한 동작을 모은 문서이다. 실행한 검증의 범위와 수치는 [테스트 결과](../../../../tests/01-Infrastructure/04-T.1-SpatialSystem/docs/03.%20Results.md)를 따른다. 해결한 항목은 지우며 번호는 다시 사용하지 않는다.

## 목차

- 미확인 항목
    - SP-21 필터의 반복 적용
    - SP-22 단위 길이가 아닌 회전
    - SP-24 내부 강체의 비용
    - SP-25 Unity 2022.3의 실행

- 제외한 항목

## 미확인 항목

### SP-21 필터의 반복 적용

- **현상:** Unity에서 충돌 무시 설정을 다시 쓰면 진행 중인 접촉이 끝났다가 다시 시작할 수 있다. 추정이며 실행으로 확인하지 않았다.
- **조건:** 접촉 중인 Collider에 같은 Layers·Masks를 다시 지정하고 Update를 반복하는 경우이다.
- **영향:** 바뀐 설정이 없는데 소비자가 Exit와 Enter를 다시 받는다.
- **현재 상태:** Unity 연결은 엔진의 현재 값과 다를 때만 설정을 쓴다. 코드로만 확인하였다.
- **해결 기준:** Unity 2D·3D에서 같은 값을 다시 지정해도 Exit와 Enter가 추가로 발생하지 않는다.

### SP-22 단위 길이가 아닌 회전

- **현상:** 길이가 1이 아닌 Quaternion을 공통 검사는 허용한다. Rapier 연결은 이를 정규화하고 Unity 연결은 그대로 엔진에 전달한다. 코드로 확인하였다.
- **조건:** 3D 형상의 자세나 Overlap 질의에 정규화하지 않은 Quaternion을 전달하는 경우이다.
- **영향:** 같은 입력에 대한 자세와 질의 결과가 엔진마다 다를 수 있다. 추정이며 Unity의 실제 처리는 확인하지 않았다.
- **현재 상태:** 미대응이다. 정규화한 Quaternion을 전달하면 해당하지 않는다.
- **해결 기준:** 같은 입력에 대해 Unity와 Rapier의 자세와 질의 결과가 같다.

### SP-24 내부 강체의 비용

- **현상:** Unity 2D의 모든 형상과 3D의 기본 형상은 수면하지 않는 Dynamic 강체를 가진다. 코드로 확인하였다.
- **조건:** 움직이지 않는 Collider가 많은 월드이다.
- **영향:** 움직이는 물체가 없어도 Update 비용이 Collider 수에 따라 늘 수 있다. 추정이며 측정하지 않았다.
- **현재 상태:** 미측정이다.
- **해결 기준:** Unity에서 움직이지 않는 Collider의 수에 따른 Update 시간을 측정하고, 그대로 둘지 개선할지 정한다.

### SP-25 Unity 2022.3의 실행

- **현상:** Core와 Bodies를 분리한 2026-12-15 이후의 구조를 Unity 2022.3에서 실행한 기록이 없다. Unity 6000.3.18f1에서는 Spatial·Selection PlayMode가 모두 통과하였다.
- **조건:** Unity 패키지의 최소 지원 버전인 2022.3에서 사용하는 경우이다.
- **영향:** 2022.3에서만 나타나는 동작 차이를 발견하지 못했을 수 있다.
- **현재 상태:** PlayMode는 미실행이다. 2022.3.60f1 정적 분석에서는 어댑터와 Unity 테스트에 컴파일 오류가 없었다.
- **해결 기준:** Unity 2022.3에서 Spatial·Selection PlayMode가 모두 통과한다.

## 제외한 항목

PhysicalSpace·공개 강체·강체 연결 API를 제거하여 다음 항목은 현재 범위에서 제외한다. PhysicalSpace를 다시 구현할 때 확인한다.

| 항목 | 다시 확인할 내용 |
| --- | --- |
| SP-01 공간에 따른 알림 차이 | 강체 없는 Collider 사이의 알림을 두 공간에서 같게 보장할지 정한다. |
| SP-02 강체 자세와 Collider 위치 | Rigidbody.position은 [다음 물리 단계 이후 Transform에 반영](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Rigidbody-position.html)되므로 생성·분리의 위치 기준을 정한다. |
| SP-03 강체 해제와 비활성 Collider | 분리 대상을 attachedRigidbody로 고르면 비활성 Collider가 함께 파괴되는지 확인한다. |
| SP-09 중력과 수면 | 매 Update의 힘 전달이 강체를 [깨어 있는 상태로 설정](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Rigidbody.AddForce.html)하여 수면을 막는지 확인한다. |
| SP-20 MeshCollider의 강체 연결 | Mesh를 지정하기 전의 attachedRigidbody 값에 따라 강체 연결이 거부되는지 확인한다. |

[Spatial System](README.md) · [Engine Binding](04.%20Engine%20Binding.md) · [테스트 결과](../../../../tests/01-Infrastructure/04-T.1-SpatialSystem/docs/03.%20Results.md)
