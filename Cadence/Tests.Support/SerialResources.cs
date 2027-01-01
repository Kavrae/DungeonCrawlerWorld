using Engine.Diagnostics;
using TestSupport;
using UIEngine.UI;

[assembly: SerialTestMember("EngineHooks", typeof(EngineHookChannel<>), nameof(EngineHookChannel<object>.Subscribe))]
[assembly: SerialTestMember("EngineHooks", typeof(DiagnosticsEngine), nameof(DiagnosticsEngine.Start))]
[assembly: SerialTestMember("HoverDelays", typeof(HoverDelays), nameof(HoverDelays.SetDelayedSeconds))]
[assembly: SerialTestMember("Fonts", typeof(TestElementServices), nameof(TestElementServices.For))]
