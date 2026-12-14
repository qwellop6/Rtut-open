namespace Rtut.PluginApi;

public interface IPlugin
{
    string Name { get; }
    void Initialize(IPluginContext ctx);
}

public interface IPluginContext
{
    string DataDir { get; }
    void Log(string message);
    void RegisterTool(ITool tool);
}

public interface ITool
{
    string Name { get; }
    string Description { get; }
    string ParametersJson { get; }
    bool Dangerous { get; }
    string Invoke(string argumentsJson);
}