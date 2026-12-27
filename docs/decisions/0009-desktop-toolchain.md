# ADR-0009: 升级桌面工具链并统一依赖版本

**Status**: Accepted
**Date**: 2026-12-27

## Context

v0.1.0 的九个项目分别声明目标框架，插件测试还会在源码中拼接 Release 和目标框架目录。升级 SDK 后，这些测试有可能复用旧二进制。项目希望跟进稳定版本，同时保留原生桌面、强类型节点、离线运行和可复现的质量门禁。

## Decision

- 以微软稳定版索引和 NuGet 稳定包为准，使用 [.NET 11](https://dotnet.microsoft.com/en-us/download/dotnet/11.0)、[Avalonia 12](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes) 和 ReactiveUI 28。更新 ADR-0001 与 ADR-0002 的版本约束，保留原有框架选择。
- 在 `global.json`、`Directory.Build.props` 和 `Directory.Packages.props` 分别维护 SDK、目标框架与 NuGet 包版本。CI 和发布流程使用相同的 SDK 系列。插件测试应从本次构建输出加载夹具。
- 遵循 [ReactiveUI 迁移指南](https://reactiveui.net/documentation/upgrading/fody-to-sourcegenerators/)，将 Fody 的 IL 织入替换为编译期源码生成，保留 `[Reactive]`、属性对外访问权限与通知语义。
- 测试使用 [xunit.v3.mtp-off](https://www.nuget.org/packages/xunit.v3.mtp-off/4.0.4) 与 VSTest 适配器，保留跨平台 `dotnet test`、Windows Cobertura 统计与独立的 Core、ViewModel 覆盖率门禁。Avalonia 生成模板的内部类型名含 XML 非法字符，统计时仅排除 `.axaml`，保留手写的 `.axaml.cs` 和其他 C# 文件。

## Consequences

- Positive: 依赖版本可统一审查，命令行、插件夹具和发布产物使用同一目标框架。
- Negative: 构建需要 .NET 11 SDK。该版本为 STS，后续须按[微软支持周期](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)继续升级。插件作者应以当前 Core 重新构建并验证 DLL。
- Trade-offs: 保留工作流 schema v1 和 `INode`、`IPort` 契约。旧版性能记录仍只代表其原始提交，升级后的窗口需要重新采样。
