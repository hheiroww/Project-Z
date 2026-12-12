# Project-Z native DirectX 12 runtime

This is a source-built Windows x64 and ARM64 DX12 runtime for MonoGame 3.8.5.1, pinned
to upstream commit `5e9fe9b100ffa67026dff97cc8adffae1414534e`.
`GpuFence.patch` and `WindowGraphicsFlags.patch` contain the changes. `Build.ps1` fetches the exact sources
and submodules, compiles their shaders, builds the DLL and PDB, and optionally
runs real GPU regression tests. Visual Studio C++ tools and CMake are required
to rebuild. Normal x64 framework/app builds use the checked-in runtime payload.
The Windows NuGet release build compiles the ARM64 payload and includes it
alongside the x64 payload under `tools/native/win-arm64`.

```powershell
./ThirdParty/MonoGame.Native/Build.ps1 -Tests
./ThirdParty/MonoGame.Native/Build.ps1 -Architecture arm64
```

The DirectX 12 window omits SDL's Vulkan flag so it can start without a Vulkan driver.
Vulkan windows retain the flag required to create their presentation surface.

Upstream turns a five-second CPU fence timeout into `DXGI_ERROR_DEVICE_HUNG`
without checking the driver's device-removal status. Its `noexcept` GPU cleanup
can then throw again while unwinding and abort with `0xC0000409`, reason 7.
The patch waits for completion while the driver reports a healthy device,
reports true device removal, checks failed queue signals, and handles the
removed-device fence sentinel. Cleanup cannot throw across the `noexcept`
boundary. Missing device-loss callbacks produce an HRESULT rather than a null
function call.

`FenceWait.cpp` delays a real GPU queue for 6.5 seconds,
then verifies device removal is reported when waiting on the fence. The unpatched
queue fails the healthy-delay test with `0x887A0006`; the patched queue passes.
The test also creates a DX12 SDL window. Its device-removal check uses the D3D12 device created by the test process.

Project-Z owns the runtime, build integration and diagnostic observer. Native
graphics HRESULTs and first-exception dumps are captured before cleanup; GPU
delay/completion notices, adapter identity and native DLL hashes are logged.
The framework's build/publish targets apply the same payload to independent
consumers. No heirowSnap dependency is introduced.

The patch addresses false fence-hang detection and fatal cleanup; it does not
repair hardware or driver faults. A genuinely removed device remains an error.
MonoGame, SDL and stb retain their original licenses in the adjacent LICENSE files.
