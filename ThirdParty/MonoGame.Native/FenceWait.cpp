#include "directx12.h"
#include "CommandQueue.h"

#ifndef PROJECTZ_FENCE_BASELINE
#include "api_MGP.h"
#endif

#include <chrono>
#include <cstdio>
#include <future>
#include <stdexcept>
#include <thread>

using Microsoft::WRL::ComPtr;

namespace
{
    void CheckWindow()
    {
#ifndef PROJECTZ_FENCE_BASELINE
        MGGameRunBehavior behavior{};
        auto* platform = MGP_Platform_Create(behavior);
        if (!platform)
            throw std::runtime_error("SDL platform initialization failed");

        mgint width = 128;
        mgint height = 96;
        auto* window = MGP_Window_Create(platform, width, height, "Project-Z DX12 Native Test");
        if (window)
            MGP_Window_Destroy(window);
        MGP_Platform_Destroy(platform);
        if (!window)
            throw std::runtime_error("The DX12 SDL window could not start with Vulkan drivers disabled");

        std::puts("PASS DirectX 12 SDL window with Vulkan drivers disabled");
#endif
    }

    ComPtr<ID3D12Device> FindHardwareDevice()
    {
        ComPtr<IDXGIFactory1> factory;
        DX::ThrowIfFailed(CreateDXGIFactory1(IID_PPV_ARGS(factory.GetAddressOf())));

        ComPtr<IDXGIAdapter1> adapter;
        for (UINT index = 0; ; ++index)
        {
            const auto result = factory->EnumAdapters1(index, adapter.ReleaseAndGetAddressOf());
            if (result == DXGI_ERROR_NOT_FOUND)
                break;
            DX::ThrowIfFailed(result);

            DXGI_ADAPTER_DESC1 description{};
            DX::ThrowIfFailed(adapter->GetDesc1(&description));
            ComPtr<ID3D12Device> device;
            if (!(description.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) &&
                SUCCEEDED(D3D12CreateDevice(adapter.Get(), D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(device.GetAddressOf()))))
            {
                std::printf("GPU PCI identity %04X:%04X\n", description.VendorId, description.DeviceId);
                return device;
            }
        }

        throw std::runtime_error("No hardware Direct3D 12 device is available");
    }

    void CheckFence(ID3D12Device* device)
    {
        using namespace std::chrono_literals;
        Graphics::CommandQueue queue(D3D12_COMMAND_LIST_TYPE_DIRECT, L"Project-Z DX12 fence test");
        queue.Create(device);
        ComPtr<ID3D12Fence> gate;
        DX::ThrowIfFailed(device->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(gate.GetAddressOf())));
        DX::ThrowIfFailed(queue.Get()->Wait(gate.Get(), 1));
        const auto pending = queue.SignalFence();
        const auto started = std::chrono::steady_clock::now();
        auto releaseGate = std::async(std::launch::async, [&gate]
        {
            std::this_thread::sleep_for(6500ms);
            return gate->Signal(1);
        });
        queue.WaitForFenceCPUBlocking(pending);
        DX::ThrowIfFailed(releaseGate.get());
        if (std::chrono::steady_clock::now() - started < 5s || !queue.IsFenceComplete(pending))
            throw std::runtime_error("The healthy GPU fence did not complete after its delayed signal");
        DX::ThrowIfFailed(device->GetDeviceRemovedReason());
        std::puts("PASS healthy hardware fence delayed for 6.5 seconds");

        ComPtr<ID3D12Device5> removableDevice;
        DX::ThrowIfFailed(device->QueryInterface(IID_PPV_ARGS(removableDevice.GetAddressOf())));
        removableDevice->RemoveDevice();
        try
        {
            queue.WaitForFenceCPUBlocking(pending);
        }
        catch (const DX::com_exception&)
        {
            if (FAILED(device->GetDeviceRemovedReason()))
            {
                std::puts("PASS removed-device fence reports failure instead of successful completion");
                return;
            }
            throw;
        }
        throw std::runtime_error("The removed-device fence was reported as complete");
    }
}

int main()
{
    try
    {
        CheckWindow();
        auto device = FindHardwareDevice();
        CheckFence(device.Get());
        return 0;
    }
    catch (const std::exception& error)
    {
        std::fprintf(stderr, "%s\n", error.what());
        return 1;
    }
}
