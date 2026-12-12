# Automatic Windows graphics selection

Publish a Windows x64 application that references the Project-Z source with the provided PowerShell command.

    ./tools/ProjectZ.GraphicsLauncher/Publish-ProjectZGraphicsApplication.ps1 -Project ./MyApp/MyApp.csproj -OutputDirectory ./publish -ArtifactsDirectory ./artifacts

The output contains the launcher and two complete application variants. Use the top-level executable as the shortcut or portable entry point. The application variants need the .NET Desktop Runtime for the application's target framework.

The launcher prefers Vulkan when Windows identifies an AMD primary display and the default Vulkan device matches it and supports graphics and presentation. It uses DirectX 12 when a compatible primary Vulkan adapter is unavailable and that variant is present. A Vulkan-only package requires a usable Vulkan device. The PROJECTZ_GRAPHICS_BACKEND environment variable accepts Auto, DirectX12 or Vulkan for that process.

Each variant carries the shaders and native runtime it was built with. The launcher forwards the original arguments, preserves the caller's working directory, and returns the selected application’s exit code.

Applications with a signed installer must include the launcher and both complete variants in their existing signed package and validate the resulting install and update. Keep backend-specific application effects in matching publish directories.