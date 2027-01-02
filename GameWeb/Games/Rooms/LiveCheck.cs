using Microsoft.JSInterop;

namespace GameWeb.Games.Rooms;

/// <summary>Scripts/reconnect.ts asks this over the live connection, to find out whether it still works after the page was in the background.</summary>
public static class LiveCheck
{
    [JSInvokable("StillThere")]
    public static bool StillThere() => true;
}
