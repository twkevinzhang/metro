using System;
using System.Collections.Generic;
using OpenCity.Sim;

namespace OpenCity.Game;

/// <summary>
/// What the advisers say. Each has a set of lines for having nothing to go by yet (start), for every grade (fine, trouble, awful),
/// and where the reason calls for other words, one named after it (protest, burning, noline, broken, nodepot, nospaces, notneeded, onlydoor).
/// Those who look after homes, shops and industry speak of what the city wants instead, by what there is to do about it,
/// unless things are awful.
/// </summary>
public static class AdviserLines
{
    /// <summary>The set of lines that goes with a piece of advice.</summary>
    public static string SetOf(Adviser who, Advice said, WantAdvice tip = default, IReadOnlyList<WantNote>? wants = null)
    {
        if (tip.Tip != WantTip.None && said.Grade != AdviceGrade.Awful)
        {
            // when it is the market that keeps firms away, the player is not to blame
            var market = tip.Tip is WantTip.Zone or WantTip.EmptyLand && wants is not null && Slump(wants);
            return $"{who}.{(market ? "market" : tip.Tip)}".ToLowerInvariant();
        }
        // only of a queue that stands there now, and only while all of it waits for the same lights
        if (said is { Fact: AdviceFact.Jam, Grade: AdviceGrade.Awful, Tip: RoadTip.OnlyDoor }) return "roads.onlydoor";
        var reason = $"{who}.{said.Fact}".ToLowerInvariant();
        if (Lines.ContainsKey(reason)) return reason;
        return $"{who}.{(said.Fact == AdviceFact.None ? "start" : said.Grade.ToString())}".ToLowerInvariant();
    }

    public static bool Has(string set) => Lines.ContainsKey(set);

    /// <summary>Whether the market holds more kinds of industry down than not.</summary>
    private static bool Slump(IReadOnlyList<WantNote> wants)
    {
        var low = 0;
        foreach (var n in wants)
            if (n is { Cause: WantCause.Market, Turn: WantTurn.Low or WantTurn.Fell }) low++;
        return low * 2 > wants.Count;
    }

    /// <summary>What a demand comes from, in a few words.</summary>
    public static string Why(in WantNote n) => string.Format(L10n.T($"want.{n.Cause}.{n.Turn}"), n.Cause switch
    {
        WantCause.Commute => n.Figure.ToString("0"),
        WantCause.Freight => n.Figure.ToString("0.0"),
        WantCause.Vacancies => (n.Figure * 100).ToString("0"),
        _ => Math.Max(0, n.Figure).ToString("#,0"),
    });

    /// <summary>What to do about it.</summary>
    /// <param name="worst">The part of happiness (a key of <see cref="Hud.MoodRows"/>) that costs people most.</param>
    public static string Tip(Adviser who, WantAdvice tip, string? worst = null) => tip.Tip switch
    {
        WantTip.None => "",
        WantTip.Enough => L10n.T($"tip.Enough.{who}"),
        // happy people make up for a quiet place, so what they miss most is worth a word too
        WantTip.Bustle when worst is not null => $"{L10n.T("tip.Bustle")}{string.Format(L10n.T("tip.Bustle.or"), L10n.T(worst + ".todo"))}",
        _ => string.Format(L10n.T($"tip.{tip.Tip}"), L10n.T(NameOf(tip.About)), tip.Cells.ToString("#,0")),
    };

    /// <summary>What to do about the roads.</summary>
    public static string Tip(RoadTip tip) => tip == RoadTip.None ? "" : L10n.T($"tip.Roads.{tip}");

    public static string NameOf(Want w) => w switch { Want.Homes => "ZoneR.high", Want.Shops => "ZoneC.low", Want.Malls => "ZoneC.high", _ => IndustryPanel.KeyOf(Wants.KindOf(w)) };

    public static string Say(string set, int turn)
    {
        var lines = Lines[set];
        var (zh, en) = lines[turn % lines.Length];
        return Settings.Language == 0 ? zh : en;
    }

    /// <summary>The figure behind it, in words; nothing while there is none.</summary>
    public static string Figure(Adviser who, Advice said)
    {
        if (said.Value < 0) return "";
        // a few that are left out are never rounded away
        var share = said.Value > 0 ? Math.Max(1, (int)MathF.Round(said.Value * 100)) : 0;
        return said.Fact switch
        {
            AdviceFact.None => "",
            AdviceFact.OutOfReach => string.Format(L10n.T("leftOut." + Service()), share),
            AdviceFact.Stretched => string.Format(L10n.T("short." + Service()), said.Value.ToString("0")),
            AdviceFact.Commute or AdviceFact.NoLine => string.Format(L10n.T(Named()), said.Value.ToString("0")),
            AdviceFact.Burning or AdviceFact.Broken or AdviceFact.NoDepot or AdviceFact.NoSpaces or AdviceFact.NoSpacesNoRoom or AdviceFact.NoPoint or AdviceFact.FullPoint or AdviceFact.Jam or AdviceFact.NoMalls => string.Format(L10n.T(Named()), said.Value.ToString("0")),
            AdviceFact.Outsiders or AdviceFact.Unschooled => string.Format(L10n.T(Named()), said.Value.ToString("#,0")),
            AdviceFact.Happiness or AdviceFact.CutProtest => string.Format(L10n.T(Named()), Hud.MoodPercent(said.Value)),
            AdviceFact.Protest => string.Format(L10n.T(Named()), Hud.MoodPercent(said.Value), (Happiness.EndsAt * 100).ToString("0")),
            _ => string.Format(L10n.T(Named()), share),
        };

        string Named() => $"advice.{who}.{said.Fact}";
        string Service() => who switch { Adviser.Police => nameof(BuildingKind.PoliceStation), Adviser.Fire => nameof(BuildingKind.FireStation), Adviser.Health => nameof(BuildingKind.Clinic), _ => nameof(BuildingKind.ElementarySchool) };
    }

    /// <summary>Every set, for the pictures that show them all.</summary>
    public static IEnumerable<(string set, int count)> All
    {
        get { foreach (var (set, lines) in Lines) yield return (set, lines.Length); }
    }

    private static readonly Dictionary<string, (string zh, string en)[]> Lines = new()
    {
        // ---- 秘書 / secretary ----
        ["homes.zone"] =
        [
            ("電話一直響，全是要找房子的。我說市長在想，您在想了吧？", "The phone will not stop: they all want a place to live. I said you were thinking about it. You are, right?"),
            ("有人在這裡上班，卻得住到外地去。給他們公寓吧。", "People work here and have to live elsewhere. Give them some apartments."),
            ("想搬進來的人排到樓下了，我倒茶倒到手痠。", "They are queuing down the stairs to move in. My arm aches from pouring tea."),
        ],
        ["homes.emptyland"] =
        [
            ("地劃好了，房子還沒長出來。您確定那裡有路、有水電？", "The land is zoned, but no homes yet. Are you sure it has a road, power and water?"),
            ("公寓區還空著一大片，先別急著再劃。", "There is plenty of empty land for apartments. No need to zone more yet."),
        ],
        ["homes.enough"] =
        [
            ("想搬來的人不多不少，我難得能準時下班。", "Not too many want to move in, not too few. I might even leave on time."),
            ("公寓目前夠住，先看看別的地方吧。", "There are enough apartments for now. Have a look at something else."),
        ],
        ["homes.morejobs"] =
        [
            ("沒有工作，搬來只能看風景。先給他們一份差事吧。", "Without work, all they could do here is enjoy the view. Find them jobs first."),
            ("再蓋公寓也沒人來，大家要的是工作。", "More apartments will not bring anybody. What they want is work."),
        ],
        ["homes.bustle"] =
        [
            ("公寓想長高，可是樓下整天沒什麼人。附近來點公司或商場吧。", "The apartments would grow taller, but hardly anybody comes by. Bring some firms or malls close to them."),
            ("沒人會在冷清的地方蓋大樓。先把人帶過來。", "Nobody builds a tower where it is quiet. Bring people there first."),
        ],
        ["homes.awful"] =
        [
            ("還好您不是真正的市長，否則我不敢想像您轄下的城市會有多糟。", "Thank goodness you are not a real mayor. I dread to think what your city would look like."),
            ("我已經開始找新工作了。推薦信我自己寫，您簽名就好。", "I have started looking for another job. I wrote the reference myself. You only need to sign."),
            ("您螢幕前那張椅子很舒服吧？居民可沒這種待遇。", "Is that chair in front of your screen comfortable? Your residents have no such luck."),
            ("要不要讀一下舊存檔？我不會說出去的。", "Would you like to load an older save? I will not tell a soul."),
        ],
        ["homes.protest"] =
        [
            ("市長，樓下那些人不是來要簽名的。", "Mayor, those people outside are not here for your autograph."),
            ("他們封了城裡最賺錢的一段路。這是全城第一次有人做對規劃。", "They closed the best-earning street in town. It is the first good planning decision this city has seen."),
            ("按暫停也沒用，他們會等您按繼續。", "Pausing the game will not help. They will wait until you press play."),
        ],
        // ---- 店長 / shopkeeper ----
        ["shops.zone"] =
        [
            ("客人在街上找不到店，錢都不知道往哪裡花。", "Customers wander about with nowhere to spend their money."),
            ("這生意我一家做不完，快給我找幾個對手來！", "There is more business than I can handle. Find me some rivals!"),
            ("有錢沒地方花，這是我聽過最難過的故事。", "Money and nowhere to spend it. The saddest story I ever heard."),
        ],
        ["shops.emptyland"] =
        [
            ("地劃好了，招牌還沒掛。店要開在有人經過的地方才行。", "The land is there, the signs are not. Shops need people passing by."),
            ("商業區還空著，先看看有沒有路和水電。", "There is still land for shops. See that it has a road, power and water."),
        ],
        ["shops.enough"] =
        [
            ("店夠多了。再開，我們就得互相買東西。", "There are enough shops. Any more and we will have to buy from each other."),
            ("客人就這麼多，再來一家我可要哭了。", "There are only so many customers. One more shop and I will cry."),
        ],
        ["shops.morehomes"] =
        [
            ("我連招牌都做好了，就差客人。先讓人搬進來吧。", "I already have the sign made. All I need is customers. Let people move in first."),
        ],
        ["shops.awful"] =
        [
            ("清倉大拍賣！店賣您，債也賣您。", "Everything must go! The shop, the debts, all yours."),
            ("我開過很多店，第一次連小偷都不想來。", "I have run many shops. This is the first one even thieves avoid."),
            ("您是不是把商業區當成背景裝飾了？", "Did you think the shops were just scenery?"),
        ],
        // ---- 工人 / factory worker ----
        ["industry.zone"] =
        [
            ("老闆們在門口等了，地呢？", "The owners are at the gate. Where is the land?"),
            ("廠商想來，我連安全帽都多準備了幾頂。", "Firms want in. I even got a few spare helmets."),
            ("機器隨時能搬進來，就等您劃地。", "The machines can move in any day. We only need you to set land aside."),
        ],
        ["industry.emptyland"] =
        [
            ("地有了，廠房還沒蓋。先看看路和水電通了沒。", "We have the land, not the factories. See whether roads, power and water are in."),
            ("空地還多著呢，別急著再劃。", "Plenty of empty land left. No rush for more."),
        ],
        ["industry.market"] =
        [
            ("這陣子景氣冷，不是您的錯，過些日子會回來。", "The market is cooling. Not your fault, it will come back."),
            ("訂單少了，全世界都一樣。這次我不怪您。", "Fewer orders, same everywhere. This time I do not blame you."),
        ],
        ["industry.enough"] =
        [
            ("廠房夠多了，先讓機器喘口氣。", "Enough factories for now. Let the machines catch their breath."),
        ],
        ["industry.commute"] =
        [
            ("員工到公司時，已經累得像下班了。", "By the time the staff get here, they look ready to go home."),
            ("有老闆來看地，在路上塞到改變主意。", "An owner came to see the site and changed his mind in the traffic."),
        ],
        ["industry.freight"] =
        [
            ("廠商想來，但貨車卡在路上，來一家勸退一家。", "Firms would come, but the lorries are stuck. Every one of them turns back."),
            ("貨車司機跟我說，他在路上過完生日了。", "A lorry driver told me he spent his birthday on the road."),
        ],
        ["industry.unshipped"] =
        [
            ("貨做好了，可是沒有倉儲收，全堆在廠裡。", "The goods are ready, but no warehouse takes them. They pile up in the yard."),
            ("貨車洗得很乾淨，因為根本沒地方送。", "The lorries are spotless. They have nowhere to go."),
        ],
        ["industry.staff"] =
        [
            ("機器有了，人呢？我一個人顧三台。", "We have the machines. Where are the people? I run three of them alone."),
            ("徵人啟事貼到都褪色了，還是沒人來。", "The help wanted sign has faded, and still nobody came."),
        ],
        ["industry.schools"] =
        [
            ("老闆問有沒有大學生，我只好把書架搬出來充數。", "They asked for graduates. All I could show them was a bookshelf."),
            ("這種工作要看說明書，先讓大家去上學吧。", "This job comes with a manual. Send people to school first."),
        ],
        ["industry.highway"] =
        [
            ("倉儲老闆問高速公路在哪，我指了很久。", "The warehouse owner asked where the highway was. I pointed for a long time."),
        ],
        ["industry.awful"] =
        [
            ("老闆一個接一個想走，現在最忙的是搬家公司。", "One owner after another wants out. The busiest trade in town is removals."),
            ("我搬磚三十年，沒看過有人把城市蓋得這麼會倒。", "Thirty years on the job, and I never saw anybody build a city this good at falling apart."),
            ("您用滑鼠點一點就下班了，我們可是真的沒班上。", "You click a few buttons and call it a day. We have no day left to call."),
        ],
        // ---- 交通警察 / traffic officer ----
        ["roads.start"] =
        [
            ("哨子準備好了。昨天還沒有人通勤，先用路把住宅和公司接起來吧。", "Whistle ready. Nobody commuted yesterday, so join homes and workplaces with a road first."),
        ],
        ["roads.fine"] =
        [
            ("一路順暢，我的哨子都快生鏽了。", "Traffic flows so well my whistle is getting rusty."),
            ("大家很快就到公司，沒藉口遲到了。", "Getting to work takes no time. They have run out of excuses for being late."),
            ("路很順。下次擴建前，先想好車要往哪裡走。", "The roads are clear. Before you build more, think where the cars will go."),
        ],
        ["roads.trouble"] =
        [
            ("車流動得很慢，我開的罰單還追得上。", "Traffic is so slow I can hand out tickets on foot."),
            ("駕駛都認得我了，有人每天在我面前停二十分鐘。", "The drivers all know me by now. Some of them stop in front of me for twenty minutes a day."),
            ("車一路走走停停，不是我手勢不對，是您路畫得不對。", "Stop and go all the way. My signals are fine. Your roads are not."),
        ],
        ["roads.awful"] =
        [
            ("這不是道路，是停車場，而且還沒收費。", "This is not a road. It is a car park, and you forgot to charge for it."),
            ("有人在車陣裡求婚，等車動的時候都金婚了。", "Somebody proposed in that queue. By the time it moved they were celebrating fifty years."),
            ("您畫這些路的時候，眼睛有看著螢幕嗎？", "When you drew these roads, were you looking at the screen?"),
        ],
        ["roads.onlydoor"] =
        [
            ("高速公路排隊排到看不見尾巴了，您只開一個門，是在辦演唱會嗎？", "You cannot see the end of the queue on the highway. One way in for everybody? Is there a concert on?"),
            ("外地來的人還卡在高速公路上，他們老闆已經在寫資遣單了。", "Everybody from out of town is stuck on the highway. Their bosses are writing the notices."),
            ("六線高速公路接一個紅綠燈，這是誰畫的？喔，是您。", "A six-lane highway that ends at one set of lights. Who draws a thing like that? Oh. You."),
        ],
        // ---- 電工 / electrician ----
        ["power.start"] =
        [
            ("還沒有人要用電。先蓋發電廠也行，我不怕等。", "Nobody needs power yet. Build a plant early if you like. I can wait."),
        ],
        ["power.fine"] =
        [
            ("家家戶戶都有電。我今天只修了一顆燈泡，還是我家的。", "Every building has power. I fixed one light bulb today, and it was mine."),
            ("電力穩定。擴建之前，記得先看剩多少餘裕。", "Power is steady. Check what is left to spare before you expand."),
            ("沒有跳電，沒有火花，沒有加班。完美。", "No outages, no sparks, no overtime. Perfect."),
        ],
        ["power.trouble"] =
        [
            ("有幾棟沒電。他們說燭光晚餐很浪漫，第一天而已。", "Some buildings have no power. Dinner by candlelight was romantic, for one night."),
            ("電線不會自己長過去，要有路、有電廠、有餘裕。", "Wires do not grow. They need a street, a plant and some capacity to spare."),
            ("有人打來問什麼時候復電，我把您的分機給他了。", "Somebody called to ask when the lights come back. I gave them your extension."),
        ],
        ["power.awful"] =
        [
            ("從太空看我們這裡，跟海沒兩樣。", "From space, you cannot tell us from the sea."),
            ("您那邊螢幕有亮吧？那就是比我們多的地方。", "Your screen is lit, I take it? Then you are already better off than we are."),
            ("愛迪生試了上千次才亮，您是打算慢慢追上他嗎？", "It took Edison a thousand tries. Are you planning to match him?"),
        ],
        // ---- 水電師傅 / plumber ----
        ["water.start"] =
        [
            ("水管都備好了。蓋好房子叫我，我自己會找水。", "Pipes are ready. Call me when there is a house. I will find the water."),
        ],
        ["water.fine"] =
        [
            ("水龍頭一開就有水，就是這麼簡單，也這麼難。", "Turn the tap and there is water. Simple as that, and as hard as that."),
            ("水壓很足，洗澡唱完三首歌都沒問題。", "The pressure is good. You can sing three songs in the shower."),
            ("供水正常。城市再長大，就要多一座抽水站。", "Supply is fine. If the city grows, plan another pump."),
        ],
        ["water.trouble"] =
        [
            ("有幾戶在接雨水，今天還是晴天。", "Some homes are collecting rainwater. It has been sunny all day."),
            ("水沒送到的地方，泡麵只能乾吃。", "Where the water does not reach, instant noodles are eaten dry."),
            ("我手上有扳手，但扳手變不出水來。", "I have a wrench. A wrench does not make water."),
        ],
        ["water.awful"] =
        [
            ("這裡旁邊就是河，您還能讓人沒水喝，真有本事。", "There is a river right there, and you still leave people thirsty. That takes talent."),
            ("沙漠的城市都打電話來關心我們了。", "Cities in the desert have called to ask if we are all right."),
            ("您起來倒杯水吧，我們這邊倒不出來。", "Go and pour yourself a glass of water. We can't."),
        ],
        // ---- 下水道工 / sewer worker ----
        ["sewage.start"] =
        [
            ("現在空氣真好。等有人搬來，你就會想起我。", "The air is lovely now. Once people move in, you will remember me."),
        ],
        ["sewage.fine"] =
        [
            ("聞不到味道，就是我最好的考績。", "If you cannot smell anything, that is my best review."),
            ("地底下一切順暢。您不用下來看，真的。", "All flows well down there. No need to come and look. Really."),
            ("沖下去的都到了該到的地方。", "What goes down ends up where it should."),
        ],
        ["sewage.trouble"] =
        [
            ("有些房子沒接下水道，鄰居已經知道了，用鼻子。", "Some houses are not on the sewer. The neighbours already know. They have noses."),
            ("我在下面都沒抱怨了，上面的人先抱怨。", "I work down there and never complain. Now the people upstairs do."),
            ("別問那條水溝為什麼是那個顏色。", "Do not ask why the gutter is that colour."),
        ],
        ["sewage.awful"] =
        [
            ("恭喜，您發明了一種新的河。", "Congratulations. You have invented a new kind of river."),
            ("幸好遊戲沒有氣味，您欠工程師一句謝謝。", "Be glad games have no smell. You owe the developers a thank-you."),
            ("整座城市就是我的辦公室了。您滿意嗎？", "The whole city is my office now. Happy?"),
        ],
        // ---- 清潔隊員 / refuse collector ----
        ["garbage.start"] =
        [
            ("還沒有人，所以還沒有垃圾。好好享受這一刻。", "No people yet, so no rubbish yet. Enjoy the moment."),
        ],
        ["garbage.fine"] =
        [
            ("街上還算乾淨，連野貓都嫌無聊。", "The streets are clean enough. Even the stray cats are bored."),
            ("垃圾車每天都繞得完。人多了，記得加蓋垃圾場。", "The trucks finish their rounds. More people will need another dump."),
            ("地上沒多少垃圾，我也不用一直彎腰。", "Not much on the ground, so not much to bend over for."),
        ],
        ["garbage.trouble"] =
        [
            ("有幾棟門口堆起來了，垃圾車不是塞在路上，就是不夠。", "It is piling up at some doors. The trucks are stuck, or there are too few."),
            ("老鼠開始挑食了，這不是好兆頭。", "The rats have become picky. That is not a good sign."),
            ("我會收垃圾，不會變魔術。", "I collect rubbish. I do not do magic."),
        ],
        ["garbage.nopoint"] =
        [
            ("垃圾車開不進步行街。在街邊蓋座服務點，我就能去那裡收。", "My truck cannot get into the walking street. Build a service point beside it and I will collect there."),
        ],
        ["garbage.awful"] =
        [
            ("垃圾山再高一點，就可以收門票了。", "A little higher and we can sell tickets to the summit."),
            ("您該不會以為垃圾桶圖示是用來刪檔案的吧？", "You did not think the bin icon was for deleting files, did you?"),
            ("整座城市都在發臭，只有您聞不到。", "The whole city reeks, and you are the only one who can't smell it."),
        ],
        // ---- 老師 / teacher ----
        ["education.start"] =
        [
            ("粉筆和耐心我都準備好了。等人口多一點，就需要第一間學校。", "I have chalk and patience. Once there are more people, we will need a first school."),
        ],
        ["education.fine"] =
        [
            ("孩子差不多都有學校念。市長，這次給您九十分。", "Nearly every child has a school nearby. Ninety out of a hundred, Mayor."),
            ("教室裡坐滿了人，還有一個在舉手，我很欣慰。", "The classroom is full, and one of them even raised a hand. I am touched."),
            ("小學夠了，接下來想想高中和大學吧。", "Elementary schools are covered. Next, think of high schools and a university."),
        ],
        ["education.trouble"] =
        [
            ("有些孩子家附近沒有小學。這題我上課有講過。", "Some children have no school nearby. I did cover this in class."),
            ("作業是『在缺學校的地方蓋小學』，您遲交了。", "Your homework was to put schools where there are none. It is late."),
            ("請您把『教育是未來』抄十遍，然後蓋一間學校。", "Please write 'education is the future' ten times, and then build a school."),
        ],
        ["education.awful"] =
        [
            ("不及格。請家長來學校一趟。喔，好多人家附近沒有學校。", "Fail. I will have to see your parents at the school. Oh wait, so many of them have none nearby."),
            ("再這樣下去，下一任市長也會是您這種程度。", "Carry on like this and the next mayor will be no better than you."),
            ("我教過很多學生。您讓我想念他們每一個。", "I have taught many pupils. You make me miss every one of them."),
        ],
        // ---- 園丁 / gardener ----
        ["parks.start"] =
        [
            ("現在到處都是樹，還不急。等城市大了，要留塊地給公園。", "There are trees everywhere, so no hurry. When the city grows, keep some land for a park."),
        ],
        ["parks.fine"] =
        [
            ("大家多半都有出門走走，花也開得特別好。", "Most people get out and about, and the flowers show it."),
            ("公園裡有人野餐，還分了我一塊蛋糕。", "Somebody was having a picnic and gave me a slice of cake."),
            ("樹要十年，公園只要您點一下。多點幾下吧。", "A tree takes ten years. A park takes you one click. Click some more."),
        ],
        ["parks.trouble"] =
        [
            ("有不少人昨天整天沒出門，盆栽都比他們常曬太陽。", "Quite a few stayed in all day. My pot plants see more sun than they do."),
            ("太遠的公園，跟沒有一樣。", "A park that is too far away might as well not be there."),
            ("我種的花很漂亮，可惜沒幾個人路過。", "My flowers are lovely. A pity so few walk past."),
        ],
        ["parks.awful"] =
        [
            ("城裡的人都快發霉了。發霉我會處理，人我不會。", "The people here are going mouldy. I can treat mould. I cannot treat people."),
            ("您上次出門曬太陽是什麼時候？難怪居民跟您一樣。", "When did you last see the sun? No wonder your residents take after you."),
            ("我種了一輩子樹，沒見過這麼灰的城市。", "A lifetime of planting trees, and I never saw a city this grey."),
        ],
        // ---- 警長 / police chief ----
        ["police.start"] =
        [
            ("小地方，大家互相認識，還用不到我。", "Small place. Everybody knows everybody. You don't need me yet."),
        ],
        ["police.fine"] =
        [
            ("街上很平靜，我的甜甜圈還是熱的。", "The streets are quiet. My doughnut is still warm."),
            ("幾乎到處都巡得到。蓋新社區時，別忘了我們。", "We can get nearly everywhere. Remember us when you build a new quarter."),
            ("今天最大的案子，是找一隻走丟的貓。", "The biggest case today was a lost cat."),
        ],
        ["police.trouble"] =
        [
            ("有些街區我們到不了，小偷比我們先知道。", "There are blocks we do not reach. The thieves found out before we did."),
            ("巡邏圖上有幾塊空白，那不是裝飾。", "There are blank spots on my patrol map. They are not decoration."),
            ("報案的人問多久會到，我只能說『看市長』。", "People ask how soon we will be there. I tell them it depends on the Mayor."),
        ],
        ["police.outsiders"] =
        [
            ("每天有一大批外地人進城，我一個都不認識。給我更多警察局，明年也一樣。", "Crowds come in from outside and I know none of them. Give me more stations. Next year too."),
            ("外地人不會進我們的小學，所以這班我得一直站下去。", "They will never sit in our schools, so I will be standing this watch for good."),
            ("省下公寓的錢，記得留給警車。", "What you save on apartments, keep for patrol cars."),
        ],
        ["police.unschooled"] =
        [
            ("我抓到的人，悔過書連名字都寫錯。先蓋小學吧。", "They cannot spell their own names on the confession. Build an elementary school first."),
            ("一間教室抵得過三台警車，而且比較安靜。", "One classroom is worth three patrol cars, and it is quieter."),
            ("白天沒地方上課的人，晚上就來找我。", "Those with no class to go to by day come to see me by night."),
        ],
        ["police.stretched"] =
        [
            ("到處都有警察局，可是到處都只有我一個人。", "There are stations everywhere, and in every one of them there is only me."),
            ("報案電話要抽號碼牌了，現在叫到上禮拜。", "Callers take a number now. We are serving last week."),
            ("人手不夠。我昨天派了那隻走丟的貓去巡邏。", "We are short of hands. Yesterday I sent the lost cat on patrol."),
        ],
        ["police.awful"] =
        [
            ("市長，我們沒有蝙蝠俠，因此我建議您蓋一些警察局。", "Mayor, we do not have Batman. I therefore suggest you build some police stations."),
            ("小偷辦了投票，您當選他們最喜歡的市長。", "The thieves held a vote. You are their favourite mayor."),
            ("要是壞規劃也犯法，我現在就得把您上銬。", "If bad planning were a crime, you would be in handcuffs by now."),
        ],
        // ---- 消防員 / firefighter ----
        ["fire.start"] =
        [
            ("人還不多，先教大家小心用火就好。", "Not many people yet. Teaching them to mind the stove will do for now."),
        ],
        ["fire.fine"] =
        [
            ("沒有火警。我們把消防車又洗了一次，亮到可以當鏡子。", "No alarms. We washed the engine again. You can see your face in it."),
            ("幾乎每個街區都趕得到，您可以安心睡覺。", "We can get to nearly every block. You can sleep soundly."),
            ("今天只救了一隻不想下樹的貓。", "All we saved today was a cat that did not want to come down."),
        ],
        ["fire.trouble"] =
        [
            ("有些地方我們趕不到，希望他們自己有水桶。", "There are places we cannot reach. I hope they own a bucket."),
            ("火不會等塞車，也不會等您蓋消防局。", "Fire does not wait for traffic, nor for you to build a station."),
            ("地圖上有幾區，我們只能用祈禱支援。", "In some quarters, all we can send is our best wishes."),
        ],
        ["fire.awful"] =
        [
            ("這麼多人沒有消防局，您是打算靠下雨嗎？", "So many people without a fire station. Is the plan to hope for rain?"),
            ("燒起來會很壯觀，建議您先截圖。", "It will be quite a sight when it burns. Take a screenshot now."),
            ("我見過大火，也見過濃煙，沒見過這種膽量。", "I have seen flames and I have seen smoke. I have never seen nerve like yours."),
        ],
        ["fire.stretched"] =
        [
            ("局蓋得夠近，人卻不夠。水管要有人拿啊。", "The stations are close enough. But somebody has to hold the hose."),
            ("我們一天跑太多趟，消防車已經自己認得路了。", "We go out so often that the engine knows the way by itself."),
            ("隊上輪班輪到連那隻貓都排進去了。", "The roster is so thin that the cat is on it."),
        ],
        ["fire.burning"] =
        [
            ("失火了！您還在這裡看我說話？", "Something is on fire! And you are sitting here reading what I say?"),
            ("現在正在燒！要聊天等我們滅完再說！", "It is burning right now! We can chat once it is out!"),
            ("快讓路！水車過不去，什麼台詞都沒用！", "Clear the way! No line of mine will help if the engine is stuck!"),
        ],
        // ---- 護理師 / nurse ----
        ["health.start"] =
        [
            ("大家目前都很健康，多喝水就好。等城市大一點再蓋診所。", "Everybody is healthy so far. Drink water. A clinic can wait until the city is bigger."),
        ],
        ["health.fine"] =
        [
            ("走幾步就有診所，候診室還有空位呢。", "There is a clinic round the corner, and a free seat in the waiting room."),
            ("居民氣色很好。您呢？記得起來動一動。", "The residents look well. And you? Get up and stretch."),
            ("今天只貼了三塊 OK 繃，其中一塊是我自己的。", "I used three plasters today, and one of them was for me."),
        ],
        ["health.trouble"] =
        [
            ("有些居民附近沒有診所，他們改上網查症狀。都說是絕症。", "Some residents have no clinic nearby, so they look up their symptoms online. It is always fatal."),
            ("救護車很快，可是再快也要有診所可以出發。", "Ambulances are fast, but they need a clinic to set off from."),
            ("小病拖成大病，大病拖到您面前。", "Small ailments become big ones, and the big ones become yours."),
        ],
        ["health.awful"] =
        [
            ("這麼多人看不到醫生。您的處方是『忍耐』嗎？", "So many people without a doctor. Is your prescription 'put up with it'?"),
            ("這座城市的病我診斷出來了，病名是市長。", "I have found out what ails this city. It is the Mayor."),
            ("您可以重新讀檔，居民只有一條命。", "You can load a save. They only get one life."),
        ],
        ["health.stretched"] =
        [
            ("診所就在巷口，隊伍也排到巷口。", "The clinic is just round the corner. So is the end of the queue."),
            ("醫生看診一位三十秒，其中二十秒是道歉。", "Thirty seconds a patient, and twenty of them are an apology."),
            ("護理師也需要護理師了。", "The nurses could do with a nurse."),
        ],
        // ---- 站長 / stationmaster ----
        ["metro.start"] =
        [
            ("現在路還夠用。哪天開始塞車，就是我出場的時候。", "The roads will do for now. The day they jam is the day I step in."),
        ],
        ["metro.fine"] =
        [
            ("列車準點，座位還有。請先下後上，謝謝合作。", "Trains on time, seats to spare. Let passengers off first, thank you."),
            ("我的錶跟列車一樣準，不，是列車跟我的錶一樣準。", "My watch is as punctual as the trains. No: the trains are as punctual as my watch."),
            ("車廂還有空間，住宅和公司旁邊都可以再加一站。", "There is room on board. Another stop by homes or offices would fill it."),
        ],
        ["metro.noline"] =
        [
            ("大家在路上耗這麼久，地底下卻空空的，多可惜。", "They spend all that time on the road while it is empty underground. What a waste."),
            ("我是站長，可是沒有列車會來。您覺得這合理嗎？", "I am a stationmaster, and no train ever comes. Does that seem right to you?"),
            ("塞車的人都在問我，捷運什麼時候通。我也在問您。", "People in the jams ask me when the metro opens. I am asking you."),
        ],
        ["metro.awful"] =
        [
            ("車廂塞滿了！有人的臉貼在玻璃上，已經三站了。", "The trains are packed! There has been a face against that window for three stops."),
            ("沙丁魚看了都搖頭，請快加開列車。", "Sardines would refuse to board. Add some trains."),
            ("您在家玩遊戲當然不擠，我們這裡連呼吸都要排隊。", "Of course it is not crowded where you sit. Down here we queue to breathe."),
        ],
        // ---- 公車司機 / bus driver ----
        ["bus.start"] =
        [
            ("引擎還沒熱呢。等居民通勤太久，再叫我開一條線。", "Engine is still cold. When people start travelling too long, give me a route."),
        ],
        ["bus.fine"] =
        [
            ("還有座位，音樂也不錯，上車吧！", "Seats free and good music. Hop on!"),
            ("今天每個人上車都跟我說早安，值得了。", "Everybody said good morning to me today. Worth it."),
            ("車上還坐得下。多設幾站，就會有更多人搭。", "There is room left. More stops would bring more riders."),
        ],
        ["bus.noline"] =
        [
            ("通勤這麼久，卻沒有半條公車路線。我車都洗好了。", "All that commuting and not one bus route. And I just washed the bus."),
            ("給我一條路線，我就少掉四十台車。", "Give me a route and I will take forty cars off the road."),
            ("站牌我自己畫好了，您只要說蓋在哪裡。", "I painted the stop signs myself. Just tell me where they go."),
        ],
        ["bus.broken"] =
        [
            ("有路線走不通！我總不能用飛的。", "There is a route I cannot drive! I am not flying a plane here."),
            ("路斷了，乘客在等，我在原地打方向燈。", "The road is gone, the passengers are waiting, and I am parked with my indicator on."),
            ("路要不通之前，有人問過公車嗎？", "Before that road went, did anybody ask the bus?"),
        ],
        ["bus.nodepot"] =
        [
            ("路線有了，站牌有了，公車呢？先蓋一座公車總站吧。", "We have a route and we have stops. The bus? Build a depot first."),
            ("我在站牌等我自己的車。沒有總站，它不會來的。", "I am at the stop waiting for my own bus. Without a depot it is not coming."),
            ("沒有總站，我的公車只好停在我家客廳。", "Without a depot, I would have to park the bus in my living room."),
        ],
        ["bus.nomalls"] =
        [
            ("客運空空的。把轉運站搬到商場旁邊，外地人就會來逛街。", "The coaches run empty. Move the terminal next to the malls and people will come in to shop."),
            ("沒人想在這裡下車。搬到三家大商場走得到的地方吧。", "Nobody wants to get off here. Move it within a walk of three big malls."),
            ("司機比乘客還多。轉運站蓋在商場旁，才有人搭。", "More drivers than riders. A terminal by the malls would fill the seats."),
        ],
        ["bus.awful"] =
        [
            ("擠到連我都快沒位子坐了，而我是司機。", "It is so full I nearly lost my seat, and I am the driver."),
            ("下一班也是滿的，再下一班也是。加車吧，老大。", "The next one is full too, and the one after. Add buses, chief."),
            ("您按了三倍速，乘客可是一秒一秒站完的。", "You had it on fast forward. The passengers stood through every second."),
        ],
        // ---- 停車場管理員 / car park attendant ----
        ["parking.start"] =
        [
            ("大家現在都找得到位子。等公司變大，您就會想起我。", "Everybody finds a space for now. Once the firms grow you will think of me."),
        ],
        ["parking.notneeded"] =
        [
            ("這座城市不管車位，蓋了也沒人來停。我就坐在這裡喝茶。", "Nobody looks for a space in this city. Build one and it stays empty. I will just sit here with my tea."),
        ],
        ["parking.fine"] =
        [
            ("沒有人找不到位子。我終於可以把報紙看完。", "Nobody goes without a space. I finally got to finish my paper."),
            ("位子夠停。再蓋下去，搭捷運的人就要變少囉。", "There are spaces enough. Build more and fewer will take the metro."),
            ("車都停得好好的，只有一台跨了兩格。我記住車牌了。", "Everybody parked nicely, except the one across two bays. I noted the plate."),
        ],
        ["parking.nopoint"] =
        [
            ("步行街上有人在等貨，貨車卻找不到地方卸。在街邊蓋座服務點吧。", "They are waiting for goods on the walking street, and the lorries have nowhere to unload. Build a service point beside it."),
            ("車進不去，東西總得有人推進去。一座服務點，一面臨馬路、一面臨步行街。", "No cars in there, so somebody has to push the goods. One service point: a street on one side, the walking street on the other."),
        ],
        ["parking.fullpoint"] =
        [
            ("推車的人今天跑了四十趟，腿都軟了。再蓋一座服務點，分擔一下。", "The cart crew did forty rounds today and can hardly stand. Another service point would share the load."),
        ],
        ["parking.nospaces"] =
        [
            ("沒位子的人乾脆不來上班了。找塊走得到的空地，蓋停車場吧。", "Those without a space just stayed at home. Find some land within a walk and build a car park."),
            ("我站在門口揮了一早上『客滿』，手好痠。", "I stood at the gate waving 'full' all morning. My arm hurts."),
            ("停車場不用蓋在門口，走得到就好。大家需要運動。", "It need not be at the door, as long as they can walk. They could use the exercise."),
        ],
        ["parking.nospacesnoroom"] =
        [
            ("位子不夠，附近也沒空地了。叫站長或公車司機來吧，我不介意。", "No spaces, and no land left for more. Call the stationmaster or the bus driver. I will not mind."),
            ("車沒地方停，我也沒地方蓋。讓他們搭車來上班吧。", "Nowhere to park and nowhere to build. Let them come by metro or bus."),
        ],
        // ---- 主持人 / host ----
        ["events.start"] =
        [
            ("燈光、音響、我，都準備好了。辦一場活動吧！", "Lights, sound and me: all set. Let us put on an event!"),
        ],
        ["events.fine"] =
        [
            ("上一場大成功！掌聲到現在還沒停，好啦，是我自己在拍。", "The last one was a hit! They are still clapping. All right, that is me."),
            ("大部分人都進得了場，下一場可以辦大一點！", "Most people got in on time. Let us go bigger next time!"),
            ("觀眾問我下一場什麼時候，我看著您喔。", "They ask when the next one is. I am looking at you."),
        ],
        ["events.trouble"] =
        [
            ("上一場有些人到得太晚，只聽到『謝謝大家』。", "Some people came so late last time that all they heard was 'good night'."),
            ("我準備了開場笑話，結果觀眾還在路上。", "I had a great opening joke. The audience was still on the road."),
            ("場館很好，問題是大家到不了場館。", "The venue is great. Getting there is not."),
        ],
        ["events.awful"] =
        [
            ("上一場的主角是空椅子，它們表現得很好。", "Empty chairs were the stars of the last show. They were very good."),
            ("我對著空氣主持了一整晚，空氣都比您捧場。", "I spent the evening hosting thin air. It was a better audience than you."),
            ("至少您還在看。各位觀眾，我們唯一的觀眾！", "At least you are watching. Ladies and gentlemen: our only spectator!"),
        ],
    };
}
