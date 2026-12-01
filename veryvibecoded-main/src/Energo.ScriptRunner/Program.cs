using System.Text.Json;
using Energo.ScriptProtocol;
using MoonSharp.Interpreter;

// No API, database, file or network execution endpoint is exposed by this scaffold.
if (args is ["--self-test"])
{
    var script = new Script(CoreModules.Preset_HardSandbox);
    var coroutine = script.CreateCoroutine(script.LoadString("return 6 * 7")).Coroutine;
    coroutine.AutoYieldCounter = 10000;
    var result = coroutine.Resume();
    if (coroutine.State != CoroutineState.Dead || result.Number != 42) return 1;
    Console.WriteLine(JsonSerializer.Serialize(new RunnerInfo("lua52-moonsharp", "1.0", false)));
    return 0;
}
Console.Error.WriteLine("Execution disabled: implement bounded IPC supervisor and validated self-only patch adapter before enabling Lua. Use --self-test to verify the dependency.");
return 2;
