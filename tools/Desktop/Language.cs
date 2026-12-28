using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public sealed partial class FiremanDesktop
{
    // Called by TextManager before any scene labels or ranks are created.
    public static string LanguageCode()
    {
        DesktopText.English = Read("language") == 1;
        return DesktopText.English ? "en" : "ru";
    }

    static readonly string[] hints = {
        "Иди влево и вправо",
        "Нажми кнопку прыжка",
        "Зажми прыжок, чтобы взлететь",
        "Спаси игрушки!",
        "Беги к выходу!",
        "Направь струю на огонь",
        "Пройди по золе, чтобы огонь погас",
        "Потуши огонька водой!",
        "Теперь прыгни на него!",
        "Туши огонь до конца!",
        "Заполни бак у гидранта",
        "У гидранта можно возродиться",
        "Спаси три игрушки на каждом уровне",
        "Берегись врагов!",
        "Осторожно, сталактиты!",
        "Прыгай на платформы",
        "Ищи тайные ходы!",
        "Войди в портал!",
        "Трать монеты в магазине",
        "Копи опыт для повышения",
        "Твой питомец всегда рядом",
        "Меня зовут Талки!",
        "Теперь ты настоящий пожарный!",
        "Можно стрелять на лету!"
    };

    public static Hashtable LocalizeTable(Hashtable table)
    {
        if (DesktopText.English)
        {
            table["res_talky_0"] = "Move left and right to walk.";
            table["res_talky_1"] = "Use the jump button.";
            table["res_talky_2"] = "Hold Jump to fly.";
            table["res_talky_23"] = "You can also shoot while flying!";
            return table;
        }
        // Keep Fireman's own translation for the rest of the campaign.
        for (int i = 0; i < hints.Length; i++) table["res_talky_" + i] = hints[i];
        table["res_inventory"] = "Штаб";
        table["res_difficulty"] = "Сложность";
        table["res_difficulty_normal"] = "Обычная";
        table["res_difficulty_hardcore"] = "Хардкор";
        table["res_difficulty_extreme"] = "Экстрим";
        table["res_harder"] = "Пройти уровни на более высокой сложности?";
        table["res_congratulations"] = "Поздравляем! Ты прошел все уровни!";
        table["res_title_monde3"] = "Горы";
        table["res_skins"] = "Костюмы";
        table["res_jetpack"] = "Ранец";
        table["res_shop_reservoir"] = "Бак для воды %s";
        table["res_shop_range"] = "Дальность струи %s";
        table["res_shop_piecex2"] = "Двойные монеты";
        table["res_shop_xpx2"] = "Двойной опыт";
        table["res_shop_maxipack"] = "Двойные монеты и опыт";
        table["res_not_enough_money"] = "Мало монет";
        table["res_rank_1"] = "Пожарный";
        table["res_rank_2"] = "Пожарный 1 класса";
        table["res_rank_3"] = "Старший пожарный";
        table["res_rank_4"] = "Мастер";
        table["res_rank_5"] = "Офицер";
        table["res_rank_7"] = "Капитан";
        table["res_rank_8"] = "Старший капитан";
        table["res_rank_10"] = "Командир части";
        table["res_shop_life"] = "Запас жизней %s";
        table["res_achiev4_title"] = "Школа пожарных";
        for (int i = 1; i <= 10; i++)
        {
            var title = (string)table["res_rank_" + i];
            table["res_achiev" + (i + 4) + "_title"] = title;
            table["res_achiev" + (i + 4) + "_desc"] = "Получи ранг " + title;
        }
        table["res_achiev29_desc"] = "Обезвредь 100 бомбометателей";
        table["res_required"] = "";
        table["res_credits_text"] = "Разработка — Clément Slempkes\nГрафика — Sandra Ferragu\nРуководители проекта — Emmanuel Robles, Loïc Kempf";
        return table;
    }

    static List<UIFont> references, originals;
    static UIFont russian, fallback;
    static readonly Dictionary<UILabel, UIFont> changedFonts = new Dictionary<UILabel, UIFont>();

    static readonly Dictionary<UILabel, string> labelKeys = new Dictionary<UILabel, string>();
    static readonly Dictionary<UILabel, Color> labelColors = new Dictionary<UILabel, Color>();
    public static void RememberLabel(UILabelTranslation component)
    {
        if (!component.translateMe) return;
        var label = component.GetComponent<UILabel>();
        if (label != null && !string.IsNullOrEmpty(label.text) && !labelKeys.ContainsKey(label))
            labelKeys.Add(label, label.text);
    }

    public static void RegisterFonts(ManagerFont manager)
    {
        references = manager.listFontRef;
        foreach (var entry in manager.listFontReplacement)
        {
            if (entry.lng == "ru") russian = entry.listFont[0];
            if (entry.lng == "default") originals = entry.listFont;
            if (entry.lng == "vi") fallback = entry.listFont[0];
        }
        changedFonts.Clear();
        labelKeys.Clear();
        labelColors.Clear();
    }

    static bool Covers(UIFont f, string value)
    {
        if (f == null || f.bmFont == null || !f.bmFont.isValid) return false;
        for (int i = 0; i < value.Length; ++i)
            if (value[i] > ' ' && f.bmFont.GetGlyph(value[i]) == null) return false;
        return true;
    }

    // Several labels (including Pause) reference the Latin atlas directly.
    // The packed Russian atlas has only a subset of uppercase letters.
    public static string LocalCaption(UILabel label, string value)
    {
        if (DesktopText.English || russian == null || string.IsNullOrEmpty(value)) return value;
        if (value == "yeah!") value = "Максимум!";
        if (value.StartsWith("[FFDC00]STAFF"))
            value = value.Replace("STAFF", "КОМАНДА").Replace("Magma Mobile CEO", "Директор Magma Mobile")
                .Replace("Magma Mobile CTO", "Технический директор").Replace("Team Leader", "Руководитель команды")
                .Replace("Developer", "Программирование").Replace("Sound Designer", "Звук")
                .Replace("Game Artist", "Графика").Replace("Level Designer", "Дизайн уровней")
                .Replace("Game Testers", "Тестирование").Replace("DEV TOOLS", "ИНСТРУМЕНТЫ")
                .Replace("SPECIAL THANKS", "ОСОБАЯ БЛАГОДАРНОСТЬ")
                .Replace("To all the Bubble Blast\nrescuers", "Всем спасателям Bubble Blast")
                .Replace("To all the Firefighters\naround the world", "Всем пожарным мира")
                .Replace("And special thanks to\n\n.:: YOU ::.", "И отдельное спасибо\n\n.:: ВАМ ::.");
        if (value.StartsWith("Level ")) value = "Уровень " + value.Substring(6);
        if (value.StartsWith("Rank ")) value = "Нужен ранг " + value.Substring(5);
        if (value.StartsWith("Сложность"))
            value = value.Replace("Normal", "Обычная").Replace("Hardcore", "Хардкор").Replace("Extreme", "Экстрим");
        for (int i = 0; i < value.Length; i++)
        {
            if ((value[i] < 'А' || value[i] > 'ё') && value[i] != 'Ё') continue;
            if (label.font == null) break;
            if (references != null && label.font == references[0] &&
                label.color.r + label.color.g + label.color.b < .9f && !labelColors.ContainsKey(label))
            {
                labelColors.Add(label, label.color);
                label.color = new Color(1, 1, 1, label.color.a);
            }
            bool fits = Covers(russian, value);
            var target = fits ? russian : fallback;
            if (target == null || label.font == target || (fits && label.font.replacement == russian)) break;
            if (!changedFonts.ContainsKey(label)) changedFonts.Add(label, label.font);
            label.font = target;
            break;
        }
        return value;
    }

    const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;

    void SetLanguage(bool english)
    {
        if (DesktopText.English == english) return;
        var type = typeof(TextManager);
        var current = type.GetField("_current", PrivateStatic);
        var old = (Hashtable)current.GetValue(null);
        var keys = new Dictionary<string, string>();
        foreach (string key in old.Keys)
        {
            string value = TextManager.GetText(key);
            if (string.IsNullOrEmpty(value)) continue;
            keys[value] = key;
            keys[value.ToUpper()] = key;
        }
        string code = english ? "en" : "ru";
        var table = (Hashtable)type.GetMethod("LoadLanguage", PrivateStatic).Invoke(null, new object[] { "string-" + code });
        if (table == null || !table.ContainsKey("res_shop")) return;
        Save("language", english ? 1 : 0);
        DesktopText.English = english;
        type.GetField("_lang", PrivateStatic).SetValue(null, code);
        current.SetValue(null, LocalizeTable(table));
        PlayerPrefs.Save();
        if (references != null && originals != null)
            for (int i = 0; i < references.Count; i++)
                if (references[i] != null) references[i].replacement = english ? originals[i] : russian;
        foreach (var entry in changedFonts)
            if (entry.Key != null && entry.Value != null) entry.Key.font = entry.Value;
        changedFonts.Clear();
        foreach (var entry in labelColors)
            if (entry.Key != null) entry.Key.color = entry.Value;
        labelColors.Clear();
        if (Vars.tabRang != null)
            for (int i = 0; i < Vars.tabRang.Length; ++i)
                Vars.tabRang[i].titre = TextManager.GetText("res_rank_" + i);
        foreach (UILabel label in Resources.FindObjectsOfTypeAll(typeof(UILabel)))
        {
            if (label == null || !label.gameObject.scene.IsValid() || string.IsNullOrEmpty(label.text)) continue;
            string key;
            if (labelKeys.TryGetValue(label, out key) || keys.TryGetValue(label.text, out key))
            {
                var tr = label.GetComponent<UILabelTranslation>();
                string translated = TextManager.GetText(key);
                if (translated != null) label.text = tr != null && tr.upperCase ? translated.ToUpper() : translated;
            }
            else if (label.name == "lblLevel" && Game != null)
                label.text = "Level " + Vars.worldToLoad + "." + Vars.levelToLoad;
            label.MarkAsChanged();
        }
        if (MenuScene != null)
            typeof(MenusManager).GetMethod("UpdateDifficultyLabel", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(MenuScene, null);
        if (Game != null && Game.mTalky != null)
        {
            var talky = Game.mTalky.GetComponent<Talky>();
            if (talky == null) return;
            const BindingFlags field = BindingFlags.NonPublic | BindingFlags.Instance;
            int id = (int)typeof(Talky).GetField("id", field).GetValue(talky);
            if (id >= 0)
            {
                string hint = TextManager.GetText("res_talky_" + id);
                typeof(Talky).GetField("leTexte", field).SetValue(talky, hint);
                typeof(Talky).GetField("charIndex", field).SetValue(talky, hint.Length);
                talky.mLabel.text = hint;
            }
        }
    }
}
