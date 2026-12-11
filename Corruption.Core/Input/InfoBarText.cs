namespace Corruption.Core;

/// The server info bar's text. The bar is often in screenshots and streams, so it never names a partner or an animation.
public static class InfoBarText
{
    public static string Of(double arousal, SceneState state) => state switch
    {
        SceneState.Earning => $"♥ {Math.Floor(arousal):0} Earning",
        SceneState.Waiting => $"♥ {Math.Floor(arousal):0} Waiting",
        SceneState.Paused => $"♥ {Math.Floor(arousal):0} Paused",
        _ => $"♥ {Math.Floor(arousal):0}",
    };
}
