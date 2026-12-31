# Spatial System 이슈 기록

Spatial System에서 아직 확인하지 못한 동작을 모은 문서이다. 실행한 검증의 범위와 수치는 [테스트 결과](../../../../tests/01-Infrastructure/04-T.1-SpatialSystem/docs/03.%20Results.md)를 따른다. 해결한 항목은 지우며 번호는 다시 사용하지 않는다.

## 목차

- 미확인 항목
    - SP-22 단위 길이가 아닌 회전
    - SP-24 내부 강체의 비용
    - SP-26 3D Rapier의 크기 변경과 접촉

- 제외한 항목

## 미확인 항목

### SP-22 단위 길이가 아닌 회전

- **현상:** 길이가 1이 아닌 Quaternion을 공통 검사는 허용한다. Rapier 연결은 이를 정규화하고 Unity 연결은 그대로 엔진에 전달한다. 코드로 확인하였다.
- **조건:** 3D 형상의 자세나 Overlap 질의에 정규화하지 않은 Quaternion을 전달하는 경우이다.
- **영향:** 같은 입력에 대한 자세와 질의 결과가 엔진마다 다를 수 있다. 추정이며 Unity의 실제 처리는 확인하지 않았다.
- **현재 상태:** 미대응이다. 정규화한 Quaternion을 전달하면 해당하지 않는다.
- **해결 기준:** 같은 입력에 대해 Unity와 Rapier의 자세와 질의 결과가 같다.

### SP-24 내부 강체의 비용

- **현상:** Unity 2D의 모든 형상과 3D의 기본 형상은 수면하지 않는 Dynamic 강체를 가진다. 코드로 확인하였다.
- **조건:** 움직이지 않는 Collider가 많은 월드이다.
- **영향:** 움직이는 물체가 없어도 Update 비용이 Collider 수에 비례해 늘어난다. Unity 6000.3.18f1 에디터에서 서로 닿지 않는 Collider가 560개이면 약 5ms, 1,120개이면 약 10ms이다.
- **현재 상태:** 이 시간 중 내부 강체가 차지하는 몫은 나누어 측정하지 않았다.
- **해결 기준:** 내부 강체의 몫을 측정하고, 그대로 둘지 개선할지 정한다.

### SP-26 3D Rapier의 크기 변경과 접촉

- **현상:** CollisionAgency3DRapier에서 닿아 있는 Collider의 크기를 줄여 떨어뜨려도 접촉이 끝나지 않는다. 실행하여 확인하였다.
- **조건:** 두 Collider의 자세가 그대로이고 크기만 바뀌는 경우이다. Box와 Capsule에서 나타나고 Sphere에서는 나타나지 않는다.
- **재현:** 크기 (10, 1, 10)의 Box를 (0, -0.5, 0)에, 크기 1의 Box를 (0, 0.49, 0)에 만들고 Update한다. 위쪽 Box의 Size를 0.2로 바꾸고 Update를 두 번 호출한다. 두 Box가 떨어져 있는데도 위쪽 Box의 Collisions가 비지 않고 1개가 남는다. Capsule은 반지름 0.25, 높이 1에서 반지름 0.1, 높이 0.2로 바꾸면 같다.
- **영향:** Exit가 전달되지 않고 접촉점이 이전 형상을 따른다. 크기를 바꾸면서 위치도 0.1 옮기면 바로 갱신된다.
- **현재 상태:** 미대응이다. 원인은 2D와 같이 Rapier가 이전 접촉점을 계속 쓰는 것이다. 2D의 대응은 [Engine Binding](04.%20Engine%20Binding.md)의 형상 변경에 있다.
- **해결 기준:** 자세를 바꾸지 않고 크기만 바꾸어도 다음 Update에서 접촉과 접촉점이 새 형상을 따른다.

## 제외한 항목

Unity의 공개 강체를 제공하지 않으므로 다음 항목은 현재 범위에서 제외한다. Unity에 PhysicalSpace를 연결할 때 확인한다.

| 항목 | 다시 확인할 내용 |
| --- | --- |
| SP-02 강체 자세와 Collider 위치 | Rigidbody.position은 [다음 물리 단계 이후 Transform에 반영](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Rigidbody-position.html)되므로 생성·분리의 위치 기준을 정한다. |
| SP-03 강체 해제와 비활성 Collider | 분리 대상을 attachedRigidbody로 고르면 비활성 Collider가 함께 파괴되는지 확인한다. |
| SP-09 중력과 수면 | 매 Update의 힘 전달이 강체를 [깨어 있는 상태로 설정](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/Rigidbody.AddForce.html)하여 수면을 막는지 확인한다. |
| SP-20 MeshCollider의 강체 연결 | Mesh를 지정하기 전의 attachedRigidbody 값에 따라 강체 연결이 거부되는지 확인한다. |
