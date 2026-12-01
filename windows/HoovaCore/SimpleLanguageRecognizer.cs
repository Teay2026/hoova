using System.Text;

namespace Hoova.Core;

/// <summary>
/// A recognizer without any model, until a better one is chosen. The writing system decides for the languages that have
/// their own; for Latin script, the most frequent words and accented letters of seven languages, each counting for a
/// share when several languages have it. It answers only when one language clearly leads; otherwise the context, the
/// title, then the system's language decide, as on the Mac.
/// </summary>
public sealed class SimpleLanguageRecognizer : ILanguageRecognizer
{
    /// <summary>A Chinese, Japanese or Korean character says as much as a short word: it weighs as three letters.</summary>
    private const int IdeographWeight = 3;

    public string? Recognize(string text)
    {
        int latin = 0, cyrillic = 0, greek = 0, arabic = 0, hebrew = 0, devanagari = 0, thai = 0, hangul = 0, kana = 0, han = 0;
        var ukrainian = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (!Rune.IsLetter(rune)) continue;
            var v = rune.Value;
            if (v is >= 0x3040 and <= 0x30FF or >= 0x31F0 and <= 0x31FF or >= 0xFF66 and <= 0xFF9D) kana += IdeographWeight;
            else if (v is >= 0x4E00 and <= 0x9FFF or >= 0x3400 and <= 0x4DBF or >= 0xF900 and <= 0xFAFF or >= 0x20000 and <= 0x2FA1F) han += IdeographWeight;
            else if (v is >= 0xAC00 and <= 0xD7AF or >= 0x1100 and <= 0x11FF or >= 0x3130 and <= 0x318F) hangul += IdeographWeight;
            else if (v is >= 0x0400 and <= 0x052F) { cyrillic++; ukrainian |= v is 0x0456 or 0x0457 or 0x0454 or 0x0491; }
            else if (v is >= 0x0370 and <= 0x03FF or >= 0x1F00 and <= 0x1FFF) greek++;
            else if (v is >= 0x0600 and <= 0x06FF or >= 0x0750 and <= 0x077F or >= 0x08A0 and <= 0x08FF or >= 0xFB50 and <= 0xFEFF) arabic++;
            else if (v is >= 0x0590 and <= 0x05FF) hebrew++;
            else if (v is >= 0x0900 and <= 0x097F) devanagari++;
            else if (v is >= 0x0E00 and <= 0x0E7F) thai++;
            else if (v < 0x0250 || v is >= 0x1E00 and <= 0x1EFF) latin++;
        }
        var total = latin + cyrillic + greek + arabic + hebrew + devanagari + thai + hangul + kana + han;
        if (total == 0) return null;
        bool Leads(int count) => count >= 0.6 * total;
        if (kana > 0 && Leads(kana + han)) return "ja";
        if (Leads(hangul)) return "ko";
        if (Leads(han)) return Chinese(text);
        if (Leads(cyrillic)) return ukrainian ? "uk" : "ru";
        if (Leads(greek)) return "el";
        if (Leads(arabic)) return "ar";
        if (Leads(hebrew)) return "he";
        if (Leads(devanagari)) return "hi";
        if (Leads(thai)) return "th";
        return Leads(latin) ? Latin(text) : null;
    }

    /// <summary>Simplified or traditional, by the characters only one of them writes.</summary>
    private static string Chinese(string text)
    {
        int simplified = 0, traditional = 0;
        foreach (var c in text)
        {
            if (SimplifiedOnly.Contains(c)) simplified++;
            else if (TraditionalOnly.Contains(c)) traditional++;
        }
        return traditional > simplified ? "zh-Hant" : "zh-Hans";
    }

    private const string SimplifiedOnly = "们这说个国来时会为学经发对后么过还现开关长问东车乐书产业从众优传体价备复头实导将岁师币广应张当总战据无显机条极标样气汉没济热状电题类给网联务动区变号员图块场认识让设话语请谈货贵资质边进运选钱铁门间阳阴陆难预领风飞马鱼鸟丽买卖专两严习亚亲简称";
    private const string TraditionalOnly = "們這說個國來時會為學經發對後麼過還現開關長問東車樂書產業從眾優傳體價備復頭實導將歲師幣廣應張當總戰據無顯機條極標樣氣漢沒濟熱狀電題類給網聯務動區變號員圖塊場認識讓設話語請談貨貴資質邊進運選錢鐵門間陽陰陸難預領風飛馬魚鳥麗買賣專兩嚴習亞親簡稱";

    private static string? Latin(string text)
    {
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        void Add(string[] codes, double weight)
        {
            foreach (var code in codes) scores[code] = scores.GetValueOrDefault(code) + weight / codes.Length;
        }
        foreach (var word in Words(text))
        {
            // An acronym is no word of any language: "PER", "HER2".
            if (word.Length > 1 && word.All(c => !char.IsLetter(c) || char.IsUpper(c))) continue;
            if (WordLanguages.TryGetValue(word.ToLowerInvariant(), out var codes)) Add(codes, 1);
        }
        foreach (var c in text.ToLowerInvariant())
        {
            if (LetterLanguages.TryGetValue(c, out var codes)) Add(codes, 0.5);
        }
        if (scores.Count == 0) return null;
        var ranked = scores.OrderByDescending(pair => pair.Value).ToArray();
        var best = ranked[0].Value;
        var second = ranked.Length > 1 ? ranked[1].Value : 0;
        return best >= 1 && best >= 1.3 * second ? ranked[0].Key : null;
    }

    /// <summary>The words of a text; an elision keeps its apostrophe as a word of its own ("l'", "dell'").</summary>
    private static IEnumerable<string> Words(string text)
    {
        var word = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsLetter(c)) { word.Append(c); continue; }
            if ((c is '\'' or '’') && word.Length > 0)
            {
                yield return word.Append('\'').ToString();
                word.Clear();
                continue;
            }
            if (word.Length > 0) { yield return word.ToString(); word.Clear(); }
        }
        if (word.Length > 0) yield return word.ToString();
    }

    private static readonly (string Code, string Words, string Letters)[] Languages =
    [
        ("fr", "le la les l' un une des du de d' et est en au aux à a ce c' cette ces cet il ils elle elles on nous vous je j' tu me m' te t' se s' qui que qu' quoi dont où ne n' pas plus ni dans par pour sur sous avec sans chez entre vers depuis pendant après avant mais ou donc car si comme aussi très bien tout tous toute toutes son sa ses leur leurs notre nos votre vos mon ma mes lui y été être avoir avait était sont ont fait faire peut cela ça déjà encore alors jusqu' lorsqu' puisqu' quand contre soit sera même autre autres toujours peu beaucoup ici là non oui",
            "éèêëàâçîïôûùœ"),
        ("en", "the a an of to in and is it that for on with as at by from this be are was were have has had not but or you we they he she his her its their our my your will would can could should there which who what when where how all more about into than then them these those after before over also just only so if no do does did been i me us him very out up one let'",
            ""),
        ("es", "el la los las lo un una unos unas de del al y e o u en es son fue ser está están estaba que qué se su sus le les me te nos por para con sin sobre entre desde hasta como más pero muy ya también cuando donde quien porque este esta estos estas ese esa eso hay ha han mi tu si no todo",
            "éñáíóú"),
        ("de", "der die das den dem des ein eine einen einem einer und oder aber nicht ist sind war waren wird werden hat haben zu zum zur mit von vom für auf aus bei nach im in an am als wie auch noch nur schon sehr mehr es sie er wir ich du ihr sich dass wenn über unter um durch kein keine man diese dieser dieses",
            "äöüßë"),
        ("it", "il lo la i gli le l' un uno una un' di d' del dello della dei degli delle dell' da dal dalla dall' in nel nella nell' su sul sulla sull' a al alla all' con per tra fra e ed o è sono era essere ha hanno che non si ci ne come più ma anche se questo questa questi quello quella loro suo sua molto quando dove perché già",
            "éèàìòù"),
        ("pt", "o a os as um uma uns umas de do da dos das d' em no na nos nas ao à aos às e ou mas que é são foi ser está estão era se seu sua seus suas por pelo pela para com sem sobre entre como mais muito também já não quando onde isso este esta esse essa ele ela eles elas nós",
            "éêàâçôãõáíóú"),
        ("nl", "de het een en van in is dat op te voor niet met zijn er aan ook als bij maar om dan nog wel naar uit door over wordt worden heeft hebben deze dit die was kan moet zal geen meer al werd tot onder hun zij wij ik je u",
            "ë"),
    ];

    private static readonly Dictionary<string, string[]> WordLanguages = Index(language => language.Words.Split(' '));

    private static readonly Dictionary<char, string[]> LetterLanguages = Index(language => language.Letters.ToCharArray());

    private static Dictionary<T, string[]> Index<T>(Func<(string Code, string Words, string Letters), IEnumerable<T>> items) where T : notnull
    {
        var index = new Dictionary<T, List<string>>();
        foreach (var language in Languages)
        {
            foreach (var item in items(language).Distinct())
            {
                if (!index.TryGetValue(item, out var codes)) index[item] = codes = [];
                codes.Add(language.Code);
            }
        }
        return index.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }
}
