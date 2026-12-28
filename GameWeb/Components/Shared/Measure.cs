using GameWeb.Games.Rooms;
using Microsoft.JSInterop;

namespace GameWeb.Components.Shared;

/// <summary>
/// Passes what happens in games on to Scripts/measure.ts, which sends it to Google Analytics if the visitor
/// has accepted that. Does nothing where analytics isn't set up (development). Never disturbs a game.
/// </summary>
public sealed class Measure(IJSRuntime js, IConfiguration config)
{
    readonly bool _on = !string.IsNullOrWhiteSpace(config["Analytics:GtmId"]);

    /// <summary>Tells the browser how this player's game stands. It works out by itself what is new.</summary>
    public Task PlayingAsync(GamePlay play) => CallAsync("jtMeasure.playing", play);

    public Task EventAsync(string name) => CallAsync("jtMeasure.event", name);

    async Task CallAsync(string function, object argument)
    {
        if (!_on) return;
        try
        {
            await js.InvokeVoidAsync(function, argument);
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException or OperationCanceledException)
        {
            // The browser has gone, or blocks the script: the game matters more than the count.
        }
    }
}
