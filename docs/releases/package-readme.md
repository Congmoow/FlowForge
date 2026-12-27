# FlowForge 桌面运行包

将整个压缩包解压到可写目录。程序自带运行时，无需安装 .NET SDK。

| 平台 | 启动方式 |
| --- | --- |
| Windows x64 | 打开 `app\FlowForge.App.exe` |
| macOS Apple Silicon | 从解压目录运行 `./app/FlowForge.App` |
| Linux x64 | 在桌面会话中从解压目录运行 `./app/FlowForge.App` |

启动后会打开一份订单示例副本。按 **F5**，运行结果应包含按顺序输出的三笔订单，最后一笔编号为 `FF-1043`。点击画布上的 CSV 节点可查看批大小。按 **Ctrl+0** 可以让全部节点回到视野内。

用 **Ctrl+O** 打开 `samples` 下的工作流。移动示例时请保留同目录的 `data` 文件夹。两个使用语言模型的示例需要在节点属性里设置相应服务的 API Key，并会在运行时访问网络。请先检查工作流的数据路径、写文件节点和模型服务地址。

自定义节点 DLL 放在 `app/plugins` 下，重启应用后加载。仅使用可信来源的插件。
