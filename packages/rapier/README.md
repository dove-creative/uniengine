# Rapier 네이티브 라이브러리

Spatial System의 Rapier 연결이 사용하는 Rapier 공식 C 바인딩의 Windows x64 빌드이다. 빌드는 UniEngine 밖의 작업 폴더에서 수행하고, 산출 DLL은 이 폴더의 [프로젝트](BlackThunder.Rapier.Native.csproj)로 NuGet 패키지 BlackThunder.Rapier.Native에 담아 [로컬 피드](../README.md)에 보관한다. UniEngine 본체가 이 패키지를 의존성으로 참조하므로, 본체를 참조하는 .NET 프로젝트는 복원할 때 DLL을 함께 받아 출력 폴더에 복사한다.

## 현재 버전

| 항목 | 값 |
| --- | --- |
| 원본 | [dimforge/rapier](https://github.com/dimforge/rapier)의 `bindings/c` |
| 원본 커밋 | [475caa3ff4646fd9a796b67d14116256f4962bc7](https://github.com/dimforge/rapier/commit/475caa3ff4646fd9a796b67d14116256f4962bc7) |
| C 바인딩 버전 | `0.36.1+c.0` |
| ABI 버전 | `1` |
| 패키지 | `BlackThunder.Rapier.Native` `0.36.1` |
| 라이선스 | Apache-2.0, [LICENSE](LICENSE) |
| 대상 | Windows x64 |
| 의존성 고정 | [Cargo.lock](Cargo.lock), SHA-256 `AD00ABDD7361DD7B12B3394FE2DAE8937584F282AA637327B475B1BCB2A9D5F5` |

패키지 버전은 C 바인딩 버전에서 빌드 메타데이터를 뺀 값이다. NuGet은 `+c.0` 같은 빌드 메타데이터로 버전을 구분하지 않으므로, 같은 원본 버전을 다시 빌드하면 네 번째 자리를 올린다(예: `0.36.1.1`).

| 패키지 안 경로 | 크기 | SHA-256 |
| --- | --- | --- |
| `runtimes/win-x64/native/rapier2d_ffi.dll` | 7,197,184바이트 | `6E9873255A552316DFA5B138F774CAE708D65A452FBE88C5DE0E000C72A5B4F5` |
| `runtimes/win-x64/native/rapier3d_ffi.dll` | 8,164,352바이트 | `37CA818F7D0AB970AAEA436D42F61CB59AD98BE01326405863645F50E6914BE8` |

패키지에는 이 문서와 LICENSE, Cargo.lock도 들어 있다. 원본 저장소에는 Cargo.lock이 없으므로 빌드 때 생성한 파일을 함께 보관한다. LICENSE는 원본 커밋의 파일과 같다. 원본에 NOTICE 파일은 없다.

## 빌드 구성

| 항목 | 값 |
| --- | --- |
| 차원·정밀도 | 2D·3D 각각 단정밀도(f32) |
| 공유 라이브러리 | `RAPIER_SHARED` 기본값(ON) |
| 프로필 | release |
| SIMD | 기본 4레인 |
| 병렬 처리·추가 기능 | 사용하지 않음 |
| C 런타임 | 정적 연결(`RUSTFLAGS=-C target-feature=+crt-static`) |
| 도구 | Rust 1.100.1, rustup 1.29.3, Visual Studio 2022 Community 17.14의 CMake 3.31.6, MSVC 19.44.35230 |

정적 C 런타임으로 빌드하여 VCRUNTIME140과 api-ms-win-crt 의존이 없다. 두 DLL은 KERNEL32·ntdll·api-ms-win-core-synch-l1-2-0에 의존하며 2D DLL은 bcryptprimitives에도 의존한다. 내보낸 함수는 2D 652개, 3D 681개이다.

원본 저장소의 루트에서 차원마다 다음 명령을 실행했다. `<n>`은 2 또는 3이다.

```powershell
$env:RUSTFLAGS = '-C target-feature=+crt-static'
cmake -S bindings/c -B build/<n>d "-DRAPIER_DIMENSION=<n>" "-DRAPIER_PRECISION=32"
cmake --build build/<n>d --config Release --parallel
ctest --test-dir build/<n>d -C Release --output-on-failure
```

산출 DLL은 `build/<n>d/cargo/release/`에 생성된다. 원본 C 바인딩의 ctest 6개(initializer_abi, array_view_abi, handle_abi, pod_abi, c_abi, cpp_abi)가 차원마다 모두 통과했다.

## 갱신 절차

1. UniEngine 밖의 작업 폴더에서 새 원본 커밋을 받고 위 구성으로 2D·3D를 빌드한 뒤 원본 ctest를 통과시킨다.
2. `include/rapier.h`의 변경에서 Spatial System 연결이 사용하는 구조체·함수·상수를 확인하고 연결 코드의 선언을 맞춘다. 연결 코드는 시작 시 ABI 버전과 구조체 크기를 검사한다.
3. Cargo.lock과 원본 LICENSE를 이 폴더에 덮어쓰고, 이 문서의 커밋·버전·크기·SHA-256과 프로젝트의 패키지 버전·원본 커밋을 갱신한다.
4. 원본 저장소의 build 폴더를 지정하여 패키지를 만든다. 명령은 UniEngine 저장소 최상위에서 실행하며, 패키지는 로컬 피드인 packages 폴더에 생성된다.

   ```powershell
   dotnet pack packages/rapier/BlackThunder.Rapier.Native.csproj -c Release -o packages -p:RapierBuildDir=<원본 저장소>/build
   ```

5. 본체의 패키지 참조와 [패키지 안내](../README.md)·[출처 목록](../source-manifest.json)의 버전·SHA-256을 갱신하고 이전 버전의 .nupkg를 삭제한다. 샘플의 잠금 파일도 [샘플 안내](../../samples/README.md)에 따라 다시 만든다.
6. 의존성 변경이므로 UniEngine 전체 테스트를 실행한다.
7. 패키지·프로젝트·Cargo.lock·LICENSE·연결 코드·문서를 함께 커밋한다.

이 폴더에는 패키지를 만드는 프로젝트와 출처 파일만 둔다. DLL은 패키지에만 담으며, 가져오기 라이브러리(.lib·.exp), 헤더, 빌드 중간 파일과 Rust 도구는 보관하지 않는다.
