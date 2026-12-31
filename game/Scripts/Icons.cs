using System.Collections.Generic;
using Godot;

namespace OpenCity.Game;

/// <summary>Original line icons, kept as inline SVG and rasterised at runtime (no import step needed).</summary>
public static class Icons
{
    private const string S = "fill='none' stroke='#fff' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'";

    private static readonly Dictionary<string, string> Svg = new()
    {
        ["crime"] = $"<path {S} d='M3 9c3-1.5 6-2 9-2s6 .5 9 2c0 5-2.5 8-5 8-1.6 0-2.6-1.5-4-1.5S9.600 17 8 17c-2.500 0-5-3-5-8z'/><path {S} d='M7 11.500h3M14 11.500h3'/>",
        ["smile"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M9 9v1M15 9v1M8 14c1.200 2 2.500 2.800 4 2.800s2.800-.8 4-2.800'/>",
        ["meh"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M9 9v1M15 9v1M8.500 15h7'/>",
        ["frown"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M9 9v1M15 9v1M8 16.500c1.200-2 2.500-2.800 4-2.800s2.800.8 4 2.800'/>",
        ["protest"] = $"<rect {S} x='4' y='3' width='16' height='10' rx='1.500'/><path {S} d='M12 13v8M12 5.800v2.700M12 10.500v.1'/>",
        ["inspect"] = $"<path {S} d='M5 3l14 8-6 1.5L10 19z'/>",
        ["road2"] = $"<path {S} d='M7 3L5 21M17 3l2 18'/><path {S} stroke-dasharray='2.5 2.5' d='M12 3v18'/>",
        ["road4"] = $"<path {S} d='M4 3L2 21M20 3l2 18'/><path {S} d='M11.2 3v18M12.8 3v18'/><path {S} stroke-width='1.5' stroke-dasharray='2 2.5' d='M7.2 3l-.8 18M16.8 3l.8 18'/>",
        ["road6"] = $"<path {S} d='M3 3L1 21M21 3l2 18'/><path {S} d='M11.2 3v18M12.8 3v18'/><path {S} stroke-width='1.2' stroke-dasharray='1.6 2.2' d='M6 3l-1 18M8.6 3l-.4 18M15.4 3l.4 18M18 3l1 18'/>",
        ["deck"] = $"<path {S} d='M2 8h20M2 11h20M7 11v9M17 11v9M2 20h20'/>",
        ["rampUp"] = $"<path {S} d='M2 19h4C12 19 12 9 18 9h4M18 9v10'/><path {S} d='M6 13V4M3 7l3-3 3 3'/>",
        ["rampDown"] = $"<path {S} d='M2 9h4c6 0 6 10 12 10h4M6 9v10'/><path {S} d='M18 4v9M15 10l3 3 3-3'/>",
        ["diamond"] = $"<path {S} d='M10.500 2v20M13.500 2v20M2 12h6M16 12h6'/><path {S} stroke-width='1.6' d='M10 3C5 5 4 8 4 11.500M10 21c-5-2-6-5-6-8.500M14 3c5 2 6 5 6 8.500M14 21c5-2 6-5 6-8.500'/>",
        ["trumpet"] = $"<path {S} d='M12.500 2v20M15.500 2v20M18 12h4'/><path {S} stroke-width='1.6' d='M12 3C5 3 2 6 2 9.500S4 12 10 12M10 12C6 12 5.500 10.500 5.500 9S8 6 12 6M16 20c3 0 4.500-3 4.500-7M16 4c3 0 4.500 3 4.500 7'/>",
        ["roundabout"] = $"<path {S} d='M12 2v20M2 12h4.500M17.500 12H22'/><rect {S} stroke-width='1.600' x='6.500' y='7.500' width='11' height='9' rx='2.500'/>",
        ["smallroundabout"] = $"<path {S} d='M12 2v5.500M12 16.500V22M2 12h5.500M16.500 12H22'/><circle {S} cx='12' cy='12' r='4.500'/>",
        ["largeroundabout"] = $"<path {S} d='M12 1v3M12 20v3M1 12h3M20 12h3'/><circle {S} cx='12' cy='12' r='8'/><circle {S} cx='12' cy='12' r='3.500'/>",
        ["cloverleaf"] = $"<path {S} d='M10.500 2v20M13.500 2v20M2 12h6M16 12h6'/><path {S} stroke-width='1.600' d='M10 10C4 10.500 3.500 4.500 6.500 4.500S10 7 10 10zM14 10c6 .5 6.500-5.500 3.500-5.500S14 7 14 10zM10 14c-6-.5-6.500 5.500-3.500 5.500S10 17 10 14zM14 14c6-.5 6.500 5.500 3.500 5.500S14 17 14 14z'/>",
        ["turn"] = $"<path {S} d='M20 12a8 8 0 1 1-2.500-5.800M20 3v4.500h-4.500'/>",
        ["oneway"] = $"<path {S} d='M3 12h15M13 6l6 6-6 6'/>",
        ["crosswalk"] = $"<path {S} d='M2 4h20M2 20h20'/><path fill='#fff' d='M4 7h2.500v10H4zM8.500 7H11v10H8.500zM13 7h2.500v10H13zM17.500 7H20v10h-2.500z'/>",
        ["walkway"] = $"<path {S} d='M4 3L2 21M20 3l2 18'/><circle cx='12' cy='6.500' r='2' fill='#fff'/><path {S} d='M12 9.500v5l-2.500 5M12 14.500l2.500 5M9 12l3-2.500 3 2.500'/>",
        ["footbridge"] = $"<path {S} d='M2 20L6 9h12l4 11M6 9V5h12v4M9 5v4M12 5v4M15 5v4'/><path {S} stroke-dasharray='2.500 2.500' d='M12 13v8'/>",
        ["servicepoint"] = $"<path {S} d='M3 4h2.500l2 11h11M9 11V5h9v6zM13.500 5v6'/><circle {S} cx='9.500' cy='19' r='1.800'/><circle {S} cx='17' cy='19' r='1.800'/>",
        ["arterial"] = $"<path {S} d='M12 2v4M12 18v4M2 12h15M14 8l4 4-4 4'/><circle cx='7' cy='6' r='2.200' fill='#5ad67a'/><circle cx='17' cy='19' r='2.200' fill='#5ad67a'/>",
        ["move"] = $"<path {S} d='M12 2v20M2 12h20M9 5l3-3 3 3M9 19l3 3 3-3M5 9l-3 3 3 3M19 9l3 3-3 3'/>",
        ["bulldoze"] = $"<path {S} d='M3 17h11v-5H8l-2 5M14 12h3l3 5h-6M2 20h20M17 7l3-3M4 8l3 3'/>",
        ["copy"] = $"<rect {S} x='9' y='9' width='12' height='12' rx='2'/><path {S} d='M15 5V4.500A1.500 1.500 0 0013.500 3h-9A1.500 1.500 0 003 4.500v9A1.500 1.500 0 004.500 15H5'/>",
        ["highway"] = $"<path {S} d='M8 3L4 21M16 3l4 18M12 4v3M12 10.500v3M12 17v3'/>",
        ["zoneR"] = $"<path {S} d='M3 11l9-7 9 7M5 10v10h14V10M10 20v-6h4v6'/>",
        ["zoneC"] = $"<path {S} d='M3 9l2-5h14l2 5M4 9h16v11H4zM9 20v-6h6v6M3 9c0 2 4 2 4 0 0 2 5 2 5 0 0 2 5 2 5 0 0 2 4 2 4 0'/>",
        ["zoneI"] = $"<path {S} d='M3 21V11l5 3v-3l5 3v-3l5 3V4h3v17zM3 21h18'/>",
        ["power"] = $"<path fill='#fff' d='M13 2L4 14h6l-1 8 9-12h-6z'/>",
        ["water"] = $"<path fill='#fff' d='M12 2C9 7 6 10 6 14a6 6 0 0012 0c0-4-3-7-6-12z'/>",
        ["traffic"] = $"<rect {S} x='8' y='2' width='8' height='20' rx='2'/><circle cx='12' cy='7' r='1.8' fill='#ff5a4e'/><circle cx='12' cy='12' r='1.8' fill='#ffd24e'/><circle cx='12' cy='17' r='1.8' fill='#5ad67a'/>",
        ["pause"] = $"<path fill='#fff' d='M6 4h4v16H6zM14 4h4v16h-4z'/>",
        ["play1"] = $"<path fill='#fff' d='M7 4l12 8-12 8z'/>",
        ["play2"] = $"<path fill='#fff' d='M3 5l9 7-9 7zM12 5l9 7-9 7z'/>",
        ["play3"] = $"<path fill='#fff' d='M1 5l7 7-7 7zM8.5 5l7 7-7 7zM16 5l7 7-7 7z'/>",
        ["box"] = $"<path {S} d='M3 7.500l9-4.500 9 4.500v9l-9 4.500-9-4.500zM3 7.500l9 4.500 9-4.500M12 12v9M7.500 5.300l9 4.500'/>",
        ["bag"] = $"<path {S} d='M5 8h14l1 13H4zM8.5 11V7a3.5 3.5 0 017 0v4'/>",
        ["coin"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M15 8.5c-1-1-5-1.5-5.5.8S15 11 15 13.5 10 17 9 15.5M12 6v12'/>",
        ["people"] = $"<circle {S} cx='9' cy='8' r='3.2'/><path {S} d='M3 20c0-4 3-6 6-6s6 2 6 6'/><circle {S} cx='17' cy='9' r='2.4'/><path {S} d='M16 14c3 0 5 2 5 5'/>",
        ["clock"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M12 7v5l3 3'/>",
        ["sun"] = $"<circle {S} cx='12' cy='12' r='4'/><path {S} d='M12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M5 19l2-2M17 7l2-2'/>",
        ["moon"] = $"<path {S} d='M20 14A8 8 0 1110 4a6.5 6.5 0 0010 10z'/>",
        ["flag"] = $"<path {S} d='M5 21V4M5 4.500c4-2 7 2 14 0v9c-7 2-10-2-14 0'/>",
        ["signature"] = $"<path {S} d='M12 2.500l2.300 4.700 5.200.7-3.800 3.600.9 5.100L12 14.200l-4.600 2.400.9-5.100L4.500 7.900l5.200-.7zM5 21h14'/>",
        ["event"] = $"<path {S} d='M3 8a2 2 0 012-2h14a2 2 0 012 2v2a2 2 0 000 4v2a2 2 0 01-2 2H5a2 2 0 01-2-2v-2a2 2 0 000-4z'/><path {S} stroke-dasharray='2 2.5' d='M14.500 6.500v11'/>",
        ["music"] = $"<path {S} d='M9 18V5.500l11-2.500v13'/><circle {S} cx='6.500' cy='18' r='2.500'/><circle {S} cx='17.500' cy='16' r='2.500'/>",
        ["ball"] = $"<circle {S} cx='12' cy='12' r='9'/><path {S} d='M12 3v18M3 12h18M5.600 5.600c3 3.500 3 9.300 0 12.800M18.400 5.600c-3 3.500-3 9.300 0 12.800'/>",
        ["vote"] = $"<path {S} d='M4 12h16v8H4zM8 12V4h8v8M10 8l1.500 1.500L14.500 6.500'/>",
        ["pin"] = $"<path {S} d='M12 21s-6-5.500-6-10a6 6 0 0112 0c0 4.500-6 10-6 10z'/><circle {S} cx='12' cy='11' r='2'/>",
        ["plus"] = $"<path {S} d='M12 5v14M5 12h14'/>",
        ["minus"] = $"<path {S} d='M5 12h14'/>",
        ["bank"] = $"<path {S} d='M3 9l9-5 9 5M5 10v8M9.5 10v8M14.5 10v8M19 10v8M3 20h18'/>",
        ["restart"] = $"<path {S} d='M4 12a8 8 0 108-8H8M8 1L5 4l3 3'/>",
        ["broken"] = $"<path {S} d='M4 7h16v13H4zM12 7l-2 4 3 3-2 6M2 7l2-3h16l2 3'/>",
        ["undo"] = $"<path {S} d='M8 4L3.500 8.500 8 13M4 8.500h10.500a5.500 5.500 0 010 11H8'/>",
        ["save"] = $"<path {S} d='M5 3h11l4 4v14H5zM8 3v6h8V3M8 21v-7h8v7'/>",
        ["load"] = $"<path {S} d='M3 7h6l2 2h10v11H3zM12 18v-6M9 14l3-3 3 3'/>",
        ["lock"] = $"<rect {S} x='5' y='11' width='14' height='10' rx='2'/><path {S} d='M8 11V7.500a4 4 0 018 0V11'/>",
        ["levelUp"] = $"<path {S} d='M5 12l7-7 7 7M5 19l7-7 7 7'/>",
        ["arrowUp"] = "<path fill='#fff' d='M12 4l8 10H4z'/>",
        ["arrowDown"] = "<path fill='#fff' d='M12 20l8-10H4z'/>",
        ["job"] = $"<rect {S} x='3' y='7' width='18' height='13' rx='2'/><path {S} d='M9 7V4h6v3M3 12h18'/>",
        ["parking"] = $"<rect {S} x='3.500' y='3.500' width='17' height='17' rx='3.500'/><path {S} stroke-width='2.400' d='M9.500 17V7.500h3.600a2.900 2.900 0 010 5.800H9.500'/>",
        ["parkRide"] = $"<rect {S} x='2.500' y='5' width='11' height='14' rx='2.500'/><path {S} d='M6.200 15.500V8.500h2.300a2 2 0 010 4H6.200M16 12h6M19 9l3 3-3 3'/>",
        ["car"] = $"<path {S} d='M3 16v-4l2-5h14l2 5v4zM3 16v2h3v-2M18 16v2h3v-2M6 12h12'/>",
        ["metro"] = $"<rect {S} x='5' y='3' width='14' height='14' rx='4'/><path {S} d='M5 11h14M9 21l2-4M15 21l-2-4'/><circle cx='9' cy='14' r='1.2' fill='#fff'/><circle cx='15' cy='14' r='1.2' fill='#fff'/>",
        ["tickOn"] = $"<rect {S} x='4' y='4' width='16' height='16' rx='3'/><path {S} d='M8 12.5l3 3 5.5-7'/>",
        ["tickOff"] = $"<rect {S} x='4' y='4' width='16' height='16' rx='3'/>",
        ["choiceOn"] = $"<circle {S} cx='12' cy='12' r='8'/><circle cx='12' cy='12' r='4.5' fill='#fff'/>",
        ["choiceOff"] = $"<circle {S} cx='12' cy='12' r='8'/>",
        ["transfer"] = $"<path {S} d='M4 9h14M14 5l4 4-4 4M20 16H6M10 12l-4 4 4 4'/>",
        ["metroLine"] = $"<circle {S} cx='5' cy='18' r='2.5'/><circle {S} cx='19' cy='6' r='2.5'/><path {S} stroke-dasharray='3 2.5' d='M7 16.5L17 7.5'/>",
        ["gear"] = $"<circle {S} cx='12' cy='12' r='3'/><path {S} d='M12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9l2.1 2.1M17 17l2.1 2.1M4.9 19.1L7 17M17 7l2.1-2.1'/><circle {S} cx='12' cy='12' r='7'/>",
        ["pan"] = $"<path {S} d='M12 2v20M2 12h20M12 2l-3 3M12 2l3 3M12 22l-3-3M12 22l3-3M2 12l3-3M2 12l3 3M22 12l-3-3M22 12l-3 3'/>",
        ["quality"] = $"<circle {S} cx='12' cy='12' r='9'/><path fill='#fff' d='M12 3a9 9 0 010 18z'/>",
        ["sewage"] = $"<path fill='#fff' d='M12 2C9.5 6 7 8.5 7 12a5 5 0 0010 0c0-3.5-2.5-6-5-10z'/><path {S} d='M2 20c2-1.5 3-1.5 5 0s3 1.5 5 0 3-1.5 5 0 3 1.5 5 0'/>",
        ["garbage"] = $"<path {S} d='M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7M14 10v7'/>",
        ["underground"] = $"<path {S} d='M2 8l10-5 10 5-10 5z'/><path {S} stroke-dasharray='2 2' d='M2 13l10 5 10-5'/><path {S} d='M12 13v8M9 18l3 3 3-3'/>",
        ["chart"] = $"<path {S} d='M4 4v16h16M9 16v-4M13.500 16V7M18 16v-6'/>",
        ["check"] = $"<path {S} stroke-width='3' d='M4.500 12.500l5 5L19.500 7'/>",
        ["level"] = $"<circle {S} cx='12' cy='12' r='9'/><circle cx='12' cy='12' r='3' fill='#fff'/>",
        ["cross"] = $"<circle cx='12' cy='12' r='10' fill='#e0483e'/><path {S} stroke-width='3' d='M8 8l8 8M16 8l-8 8'/>",
        ["density"] = $"<path {S} d='M3 21h18M5 21v-6l4-3 4 3v6'/><path {S} stroke-dasharray='2 2.4' d='M13 21V5h7v16M16 9h1M16 13h1M16 17h1'/>",
        ["sound"] = $"<path {S} d='M4 9.5h3.5L12 6v12l-4.5-3.5H4z'/><path {S} d='M15.5 9.5c1.3 1.4 1.3 3.6 0 5M18 7c2.7 2.8 2.7 7.2 0 10'/>",
        ["muted"] = $"<path {S} d='M4 9.5h3.5L12 6v12l-4.5-3.5H4z'/><path {S} d='M16 9.5l5 5M21 9.5l-5 5'/>",
        ["walk"] = $"<circle {S} cx='13' cy='4' r='2'/><path {S} d='M12 9l-1 6 3 3 1 4M11 15l-3 6M12 9l-4 2-1 3M12 9l2 3 3 1'/>",
        ["bus"] = $"<rect {S} x='4' y='3' width='16' height='15' rx='3'/><path {S} d='M4 11h16M7 18v3M17 18v3'/><circle cx='8' cy='14.5' r='1.2' fill='#fff'/><circle cx='16' cy='14.5' r='1.2' fill='#fff'/>",
        ["busStop"] = $"<path {S} d='M7 22V3'/><rect {S} x='7' y='3' width='12' height='9' rx='2'/><path {S} d='M10 9.5h6M10.5 6.5h5'/><path {S} d='M4 22h6'/>",
        ["busLine"] = $"<path {S} d='M5 18C5 8 12 16 12 8s7-2 7 8'/><circle cx='5' cy='18' r='2.6' fill='#fff'/><circle cx='12' cy='8' r='2.6' fill='#fff'/><circle cx='19' cy='16' r='2.6' fill='#fff'/>",
        ["busLane"] = $"<path {S} d='M5 3L3 21M19 3l2 18'/><path {S} stroke-dasharray='2.5 2.5' d='M10 3l-.6 18'/><path fill='#fff' d='M13 3h4.2l1.6 18h-6.2z'/>",
        ["school1"] = $"<path {S} d='M4 21V10l8-6 8 6v11zM10 21v-5h4v5M12 4V1.5h3'/><circle {S} cx='12' cy='11.5' r='1.6'/>",
        ["school2"] = $"<path {S} d='M2 21V11h6V6h8v5h6v10zM10 21v-4h4v4M5 14.5h1M5 17.5h1M18 14.5h1M18 17.5h1M11 9.5h2M11 13h2'/>",
        ["university"] = $"<path {S} d='M2 9.5l10-5.5 10 5.5-10 5.5zM6 12v5c3.2 2.6 8.8 2.6 12 0v-5M22 9.5V16'/>",
        ["parkS"] = $"<path {S} d='M12 21v-7M12 14a5 5 0 115-5 5 5 0 01-5 5zM5 21h14'/>",
        ["parkL"] = $"<path {S} d='M8 21v-6M8 15a4.5 4.5 0 114.5-4.5A4.5 4.5 0 018 15zM17 21v-4M13.6 17L17 9l3.4 8zM2 21h20'/>",
        ["police"] = $"<path {S} d='M12 2.5l7.5 3v5.6c0 4.6-3.2 8.3-7.5 10.4-4.3-2.1-7.5-5.8-7.5-10.4V5.5z'/><path {S} d='M12 8l1.2 2.5 2.7.4-2 1.9.5 2.7-2.4-1.3-2.4 1.3.5-2.7-2-1.9 2.7-.4z'/>",
        ["fire"] = $"<path {S} d='M12 2.5c.6 3.6 5.5 5.8 5.5 11a5.5 5.5 0 01-11 0c0-2.2 1-3.6 2.2-4.8.2 1.6.9 2.5 1.8 2.9C10 8.500 10.600 5 12 2.5z'/><path {S} d='M12 19c-1.500 0-2.500-1.100-2.500-2.500 0-1.400 1.300-2.200 2.500-3.800 1.200 1.600 2.500 2.400 2.500 3.800 0 1.400-1 2.500-2.500 2.500z'/>",
        ["clinic"] = $"<rect {S} x='3.5' y='3.5' width='17' height='17' rx='3.5'/><path {S} stroke-width='2.6' d='M12 7.5v9M7.5 12h9'/>",
        ["globe"] = $"<circle {S} cx='12' cy='12' r='8.5'/><ellipse {S} cx='12' cy='12' rx='3.6' ry='8.5'/><path {S} d='M3.5 12h17M5 7.5h14M5 16.5h14'/>",
        ["dollar"] = $"<path {S} stroke-width='2.4' d='M16.5 7.5c-1.2-1.6-7.6-2.2-8 1.2S16.5 11.2 16.5 15s-7 4-9 1.8M12 3v18'/>",
        ["abandoned"] = $"<path {S} d='M4 21V9l8-5 8 5v12M4 21h16M9 21l1.5-5-2-3 2.5-4M15 13l2 2M17 13l-2 2'/>",
        ["empty"] = $"<circle {S} cx='12' cy='8' r='3.4'/><path {S} d='M5 21c0-4.5 3.2-7 7-7s7 2.5 7 7M3 3l18 18'/>",
        ["jam"] = $"<path {S} d='M5 12l1.6-4.5h10.8L19 12M3.5 12h17v5.5h-17zM6.5 17.5V20M17.5 17.5V20'/><circle cx='7.5' cy='14.8' r='1.2' fill='#fff'/><circle cx='16.5' cy='14.8' r='1.2' fill='#fff'/><path {S} d='M9 4.5h6'/>",
        ["truck"] = $"<path {S} d='M2 6h12v11H2zM14 10h4.500l3.500 4v3h-8M2 17h20'/><circle {S} cx='7' cy='18.500' r='2'/><circle {S} cx='17.500' cy='18.500' r='2'/>",
        ["idleLand"] = $"<rect {S} x='3' y='3' width='18' height='18' rx='1.500' stroke-dasharray='3.500 2.800'/><path {S} d='M12 7.500v5l3.200 2'/>",
        ["faceGood"] = $"<circle {S} cx='12' cy='12' r='9'/><circle cx='9' cy='10' r='1.300' fill='#fff'/><circle cx='15' cy='10' r='1.300' fill='#fff'/><path {S} d='M8 14.500c2 2.600 6 2.600 8 0'/>",
        ["faceMid"] = $"<circle {S} cx='12' cy='12' r='9'/><circle cx='9' cy='10' r='1.300' fill='#fff'/><circle cx='15' cy='10' r='1.300' fill='#fff'/><path {S} d='M8.500 15.500h7'/>",
        ["faceBad"] = $"<circle {S} cx='12' cy='12' r='9'/><circle cx='9' cy='10' r='1.300' fill='#fff'/><circle cx='15' cy='10' r='1.300' fill='#fff'/><path {S} d='M8 16.500c2-2.600 6-2.600 8 0'/>",
        ["starSmall"] = $"<path {S} d='M12 7.6l1.5 3 3.3.5-2.4 2.3.6 3.3-3-1.6-3 1.6.6-3.3-2.4-2.3 3.3-.5z'/>",
        ["star"] = $"<path {S} d='M12 3l2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1L3.2 9.5l6.1-.9z'/>",
        // the large demo cities: the star, and what the city moves by
        ["starCar"] = $"<g transform='translate(-1.5 -1.5) scale(.66)'><path {S} stroke-width='2.6' d='M12 3l2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1L3.2 9.5l6.1-.9z'/></g><g transform='translate(9.5 10) scale(.6)'><path {S} stroke-width='2.8' d='M3 16v-4l2-5h14l2 5v4zM3 16v2h3v-2M18 16v2h3v-2M6 12h12'/></g>",
        ["starMetro"] = $"<g transform='translate(-1.5 -1.5) scale(.66)'><path {S} stroke-width='2.6' d='M12 3l2.7 5.6 6.1.9-4.4 4.3 1 6.1L12 17l-5.4 2.9 1-6.1L3.2 9.5l6.1-.9z'/></g><g transform='translate(9.5 9) scale(.6)'><rect {S} stroke-width='2.8' x='5' y='3' width='14' height='14' rx='4'/><path {S} stroke-width='2.8' d='M5 11h14M9 21l2-4M15 21l-2-4'/><circle cx='9' cy='14' r='1.4' fill='#fff'/><circle cx='15' cy='14' r='1.4' fill='#fff'/></g>",
    };

    private static readonly Dictionary<(string, int, Color), Texture2D> Cache = new();
    private static readonly Dictionary<(string, Color, bool), Texture2D> Bubbles = new();

    /// <summary>A white speech bubble with the icon inside, its tail ending at the bottom centre; <paramref name="filled"/>: the bubble in the colour and the icon white.</summary>
    public static Texture2D Bubble(string name, Color tint, bool filled = false, int px = 128)
    {
        if (Bubbles.TryGetValue((name, tint, filled), out var t)) return t;
        var hue = "#" + tint.ToHtml(false);
        var body = filled ? Svg[name] : Svg[name].Replace("#fff", hue);
        var svg = "<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24'>"
            + $"<path fill='{(filled ? hue : "#fdfdfb")}' stroke='{(filled ? "#fff" : "#26313d")}' stroke-width='0.9' stroke-linejoin='round' d='M12 1.2a9.3 9.3 0 019.3 9.3c0 4.6-3.4 8.2-7.2 9.1L12 23.2l-2.1-3.6C6.1 18.7 2.7 15.1 2.7 10.5A9.3 9.3 0 0112 1.2z'/>"
            + $"<g transform='translate(5.4 3.9) scale(0.55)'>{body}</g></svg>";
        var img = new Image();
        img.LoadSvgFromString(svg, px / 24f);
        img.GenerateMipmaps();
        t = ImageTexture.CreateFromImage(img);
        Bubbles[(name, tint, filled)] = t;
        return t;
    }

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
