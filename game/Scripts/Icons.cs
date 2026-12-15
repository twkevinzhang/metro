using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>Original line icons, kept as inline SVG and rasterised at runtime (no import step needed).</summary>
public static class Icons
{
    private const string S = "fill='none' stroke='#fff' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'";

    private static readonly Dictionary<string, string> Svg = new()
    {
        ["inspect"] = $"<path {S} d='M5 3l14 8-6 1.5L10 19z'/>",
        ["road2"] = $"<path {S} d='M7 3L5 21M17 3l2 18'/><path {S} stroke-dasharray='2.5 2.5' d='M12 3v18'/>",
        ["road4"] = $"<path {S} d='M4 3L2 21M20 3l2 18'/><path {S} d='M11.2 3v18M12.8 3v18'/><path {S} stroke-width='1.5' stroke-dasharray='2 2.5' d='M7.2 3l-.8 18M16.8 3l.8 18'/>",
        ["road6"] = $"<path {S} d='M3 3L1 21M21 3l2 18'/><path {S} d='M11.2 3v18M12.8 3v18'/><path {S} stroke-width='1.2' stroke-dasharray='1.6 2.2' d='M6 3l-1 18M8.6 3l-.4 18M15.4 3l.4 18M18 3l1 18'/>",
        ["oneway"] = $"<path {S} d='M3 12h15M13 6l6 6-6 6'/>",
        ["bulldoze"] = $"<path {S} d='M3 17h11v-5H8l-2 5M14 12h3l3 5h-6M2 20h20M17 7l3-3M4 8l3 3'/>",
        ["zoneR"] = $"<path {S} d='M3 11l9-7 9 7M5 10v10h14V10M10 20v-6h4v6'/>",
        ["zoneC"] = $"<path {S} d='M3 9l2-5h14l2 5M4 9h16v11H4zM9 20v-6h6v6M3 9c0 2 4 2 4 0 0 2 5 2 5 0 0 2 5 2 5 0 0 2 4 2 4 0'/>",
        ["zoneI"] = $"<path {S} d='M3 21V11l5 3v-3l5 3v-3l5 3V4h3v17zM3 21h18'/>",
        ["power"] = $"<path fill='#fff' d='M13 2L4 14h6l-1 8 9-12h-6z'/>",
        ["water"] = $"<path fill='#fff' d='M12 2C9 7 6 10 6 14a6 6 0 0012 0c0-4-3-7-6-12z'/>",
        ["traffic"] = $"<rect {S} x='8' y='2' width='8' height='20' rx='2'/><circle cx='12' cy='7' r='1.8' fill='#ff5a4e'/><circle cx='12' cy='12' r='1.8' fill='#ffd24e'/><circle cx='12' cy='17' r='1.8' fill='#5ad67a'/>",
        ["budget"] = $"<path {S} d='M3 20h18M5 20V12M10 20V7M15 20v-9M20 20V4'/>",
        ["pause"] = $"<path fill='#fff' d='M6 4h4v16H6zM14 4h4v16h-4z'/>",
        ["play1"] = $"<path fill='#fff' d='M7 4l12 8-12 8z'/>",
        ["play2"] = $"<path fill='#fff' d='M3 5l9 7-9 7zM12 5l9 7-9 7z'/>",
        ["play3"] = $"<path fill='#fff' d='M1 5l7 7-7 7zM8.5 5l7 7-7 7zM16 5l7 7-7 7z'/>",
        ["coin"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M15 8.5c-1-1-5-1.5-5.5.8S15 11 15 13.5 10 17 9 15.5M12 6v12'/>",
        ["people"] = $"<circle {S} cx='9' cy='8' r='3.2'/><path {S} d='M3 20c0-4 3-6 6-6s6 2 6 6'/><circle {S} cx='17' cy='9' r='2.4'/><path {S} d='M16 14c3 0 5 2 5 5'/>",
        ["clock"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M12 7v5l3 3'/>",
        ["sun"] = $"<circle {S} cx='12' cy='12' r='4'/><path {S} d='M12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M5 19l2-2M17 7l2-2'/>",
        ["moon"] = $"<path {S} d='M20 14A8 8 0 1110 4a6.5 6.5 0 0010 10z'/>",
        ["plus"] = $"<path {S} d='M12 5v14M5 12h14'/>",
        ["minus"] = $"<path {S} d='M5 12h14'/>",
        ["bank"] = $"<path {S} d='M3 9l9-5 9 5M5 10v8M9.5 10v8M14.5 10v8M19 10v8M3 20h18'/>",
        ["restart"] = $"<path {S} d='M4 12a8 8 0 108-8H8M8 1L5 4l3 3'/>",
        ["broken"] = $"<path {S} d='M4 7h16v13H4zM12 7l-2 4 3 3-2 6M2 7l2-3h16l2 3'/>",
        ["save"] = $"<path {S} d='M5 3h11l4 4v14H5zM8 3v6h8V3M8 21v-7h8v7'/>",
        ["load"] = $"<path {S} d='M3 7h6l2 2h10v11H3zM12 18v-6M9 14l3-3 3 3'/>",
        ["arrowUp"] = "<path fill='#fff' d='M12 4l8 10H4z'/>",
        ["arrowDown"] = "<path fill='#fff' d='M12 20l8-10H4z'/>",
        ["job"] = $"<rect {S} x='3' y='7' width='18' height='13' rx='2'/><path {S} d='M9 7V4h6v3M3 12h18'/>",
        ["car"] = $"<path {S} d='M3 16v-4l2-5h14l2 5v4zM3 16v2h3v-2M18 16v2h3v-2M6 12h12'/>",
        ["metro"] = $"<rect {S} x='5' y='3' width='14' height='14' rx='4'/><path {S} d='M5 11h14M9 21l2-4M15 21l-2-4'/><circle cx='9' cy='14' r='1.2' fill='#fff'/><circle cx='15' cy='14' r='1.2' fill='#fff'/>",
        ["metroLine"] = $"<circle {S} cx='5' cy='18' r='2.5'/><circle {S} cx='19' cy='6' r='2.5'/><path {S} stroke-dasharray='3 2.5' d='M7 16.5L17 7.5'/>",
        ["gear"] = $"<circle {S} cx='12' cy='12' r='3'/><path {S} d='M12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9l2.1 2.1M17 17l2.1 2.1M4.9 19.1L7 17M17 7l2.1-2.1'/><circle {S} cx='12' cy='12' r='7'/>",
        ["pan"] = $"<path {S} d='M12 2v20M2 12h20M12 2l-3 3M12 2l3 3M12 22l-3-3M12 22l3-3M2 12l3-3M2 12l3 3M22 12l-3-3M22 12l-3 3'/>",
        ["quality"] = $"<circle {S} cx='12' cy='12' r='9'/><path fill='#fff' d='M12 3a9 9 0 010 18z'/>",
        ["sewage"] = $"<path fill='#fff' d='M12 2C9.5 6 7 8.5 7 12a5 5 0 0010 0c0-3.5-2.5-6-5-10z'/><path {S} d='M2 20c2-1.5 3-1.5 5 0s3 1.5 5 0 3-1.5 5 0 3 1.5 5 0'/>",
        ["garbage"] = $"<path {S} d='M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7M14 10v7'/>",
        ["underground"] = $"<path {S} d='M2 8l10-5 10 5-10 5z'/><path {S} stroke-dasharray='2 2' d='M2 13l10 5 10-5'/><path {S} d='M12 13v8M9 18l3 3 3-3'/>",
        ["cross"] = $"<circle cx='12' cy='12' r='10' fill='#e0483e'/><path {S} stroke-width='3' d='M8 8l8 8M16 8l-8 8'/>",
        ["density"] = $"<path {S} d='M3 21h18M5 21v-6l4-3 4 3v6'/><path {S} stroke-dasharray='2 2.4' d='M13 21V5h7v16M16 9h1M16 13h1M16 17h1'/>",
        ["sound"] = $"<path {S} d='M4 9.5h3.5L12 6v12l-4.5-3.5H4z'/><path {S} d='M15.5 9.5c1.3 1.4 1.3 3.6 0 5M18 7c2.7 2.8 2.7 7.2 0 10'/>",
        ["bus"] = $"<rect {S} x='4' y='3' width='16' height='15' rx='3'/><path {S} d='M4 11h16M7 18v3M17 18v3'/><circle cx='8' cy='14.5' r='1.2' fill='#fff'/><circle cx='16' cy='14.5' r='1.2' fill='#fff'/>",
        ["busStop"] = $"<path {S} d='M7 22V3'/><rect {S} x='7' y='3' width='12' height='9' rx='2'/><path {S} d='M10 9.5h6M10.5 6.5h5'/><path {S} d='M4 22h6'/>",
        ["busLine"] = $"<path {S} d='M5 18C5 8 12 16 12 8s7-2 7 8'/><circle cx='5' cy='18' r='2.6' fill='#fff'/><circle cx='12' cy='8' r='2.6' fill='#fff'/><circle cx='19' cy='16' r='2.6' fill='#fff'/>",
        ["busLane"] = $"<path {S} d='M5 3L3 21M19 3l2 18'/><path {S} stroke-dasharray='2.5 2.5' d='M10 3l-.6 18'/><path fill='#fff' d='M13 3h4.2l1.6 18h-6.2z'/>",
        ["star"] = $"<path {S} d='M12 3l2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1L3.2 9.5l6.1-.9z'/>",
    };

    private static readonly Dictionary<(string, int, Color), Texture2D> Cache = new();

    public static Texture2D Texture(string name, int px = 48, Color? tint = null)
    {
        var col = tint ?? Colors.White;
        if (Cache.TryGetValue((name, px, col), out var t)) return t;
        var hex = "#" + col.ToHtml(false);
        var body = Svg[name].Replace("#fff", hex);
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24'>{body}</svg>";
        var img = new Image();
        img.LoadSvgFromString(svg, px / 24f);
        t = ImageTexture.CreateFromImage(img);
        Cache[(name, px, col)] = t;
        return t;
    }
}
