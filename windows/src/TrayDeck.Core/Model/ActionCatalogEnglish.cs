namespace TrayDeck.Core.Model;

/// <summary>
/// English names for the action catalogue and its categories. The Korean names stay the source of
/// truth (they are also written into user profiles); the Studio shows these when the UI language is
/// English, so an action list never mixes languages.
/// </summary>
public static class ActionCatalogEnglish
{
    public static readonly Dictionary<string, string> Category = new()
    {
        ["앱"] = "Apps", ["파일"] = "Files", ["입력"] = "Input", ["시스템"] = "System",
        ["오디오"] = "Audio", ["미디어"] = "Media", ["방송"] = "Streaming", ["자동화"] = "Automation",
        ["조작대"] = "Deck", ["모니터"] = "Display", ["전원"] = "Power",
    };

    public static readonly Dictionary<string, string> Name = new()
    {
        ["app.launch"] = "Launch a program",
        ["app.focus"] = "Focus a window",
        ["app.close"] = "Ask the app to close",
        ["process.terminate"] = "Force a process to end",
        ["url.open"] = "Open a URL",
        ["file.open"] = "Open a file",
        ["folder.open"] = "Open a folder",
        ["keyboard.hotkey"] = "Keyboard shortcut",
        ["keyboard.text"] = "Type text",
        ["mouse.move"] = "Move the mouse",
        ["mouse.click"] = "Click the mouse",
        ["mouse.scroll"] = "Mouse wheel",
        ["system.screenshot"] = "Save a screenshot",
        ["audio.master.set"] = "Set master volume",
        ["audio.master.step"] = "Nudge master volume",
        ["audio.master.mute"] = "Mute master audio",
        ["audio.mic.mute"] = "Mute the microphone",
        ["audio.app.set"] = "Set an app's volume",
        ["audio.app.mute"] = "Mute an app",
        ["audio.device.select"] = "Open output device settings",
        ["media.toggle"] = "Play / pause",
        ["media.play"] = "Play",
        ["media.pause"] = "Pause",
        ["media.stop"] = "Stop",
        ["media.next"] = "Next track",
        ["media.previous"] = "Previous track",
        ["media.seek"] = "Seek",
        ["media.rate"] = "Playback speed",
        ["media.open"] = "Open video/music (PC)",
        ["media.playlist"] = "Open a playlist (PC)",
        ["obs.scene"] = "Switch the OBS scene",
        ["obs.record"] = "Toggle OBS recording",
        ["obs.stream"] = "Toggle the OBS stream",
        ["discord.mute"] = "Discord mic (shortcut)",
        ["discord.deafen"] = "Discord headphones (shortcut)",
        ["script.run"] = "Run an approved script",
        ["macro.run"] = "Run a macro",
        ["macro.cancel"] = "Cancel a macro",
        ["automation.pause"] = "Toggle automation pause",
        ["deck.page"] = "Switch the deck page",
        ["deck.profile"] = "Switch the profile",
        ["deck.ambient"] = "Start the ambient screen",
        ["display.brightness"] = "Monitor brightness",
        ["display.off"] = "Turn the monitor off",
        ["pc.lock"] = "Lock the PC",
        ["pc.sleep"] = "Sleep",
        ["pc.hibernate"] = "Hibernate",
        ["pc.shutdown"] = "Shut down",
        ["pc.restart"] = "Restart",
        ["pc.abort"] = "Cancel a scheduled shutdown",
        ["pc.schedule"] = "Schedule shutdown/restart",
        ["pc.wake"] = "Turn the PC on (Wake-on-LAN)",
    };
}
