namespace FlowForge.App.ViewModels;

/// <summary>
/// Toolbox 中可拖放到画布的节点模板。
/// </summary>
/// <param name="TypeId">节点类型标识。</param>
/// <param name="Title">节点显示标题。</param>
/// <param name="Inputs">输入端口模板。</param>
/// <param name="Outputs">输出端口模板。</param>
public sealed record NodeTemplateViewModel(
    string TypeId,
    string Title,
    IReadOnlyList<PortTemplateViewModel> Inputs,
    IReadOnlyList<PortTemplateViewModel> Outputs)
{
    /// <summary>节点在工具箱中的功能分组。</summary>
    public string Category => TypeId.Split('.').ElementAtOrDefault(1) switch
    {
        "datasource" => "数据源",
        "transform" => "数据处理",
        "llm" => "大语言模型",
        "sink" => "输出",
        _ => "插件",
    };

    /// <summary>分组首项在过滤后仍应显示分类标题。</summary>
    public bool StartsGroup { get; init; }
}
