using static DesktopText;
using UnityEngine;

// Use Fireman's original Spine slots and atlas, without changing the solo skin.
public sealed partial class FiremanDesktop
{
    static readonly string[] outfits = { "Пожарный", "Доктор", "Девушка", "Полярник", "Йети", "Дед Мороз", "Тиролька" };
    static readonly string[] outfitsEn = { "Firefighter", "Doctor", "Girl", "Explorer", "Yeti", "Santa", "Tyrolean" };
    int hat, jacket;
    Spine.Skeleton preview;
    readonly float[] vertices = new float[8];

    static bool Own(int id) => id == 0 || (id > 0 && id < Skins.All.Length && Vars.getObjetShopStep("custom_fireman_skin" + id) > 0);
    static int Outfit(string key, int current)
    {
        int id = Read(key, current);
        return Own(id) ? id : 0;
    }
    static int Head => Outfit("lanHead", Vars.getSkinHead());
    static int Jacket => Outfit("lanJacket", Vars.getSkinJacket());

    void Dress()
    {
        hat = Head;
        jacket = Jacket;
        preview = null;
        Show(Page.Wardrobe);
    }

    int Part(int id, int y, string label)
    {
        Label(554, y, 476, 37, label, 21, Ice);
        if (Button(556, y + 43, 67, 58, "<")) id = (id + outfits.Length - 1) % outfits.Length;
        if (Button(961, y + 43, 67, 58, ">")) id = (id + 1) % outfits.Length;
        Label(628, y + 44, 327, 54, (English ? outfitsEn : outfits)[id], 25, Own(id) ? Gold : Color.white);
        return id;
    }

    void WardrobeUI()
    {
        Panel(174, 72, 932, 570, L("Гардероб для кооператива", "Co-op wardrobe"));
        Fill(225, 187, 283, 316, Steel);
        hat = Part(hat, 198, L("Голова", "Head"));
        jacket = Part(jacket, 328, L("Костюм", "Outfit"));
        DrawOutfit();
        bool open = Own(hat) && Own(jacket);
        Label(522, 455, 545, 47, open ? L("Открыто", "Unlocked") : L("Для выбора откройте костюм в магазине", "Unlock this outfit in the shop to wear it"), 20, Ice);
        if (Button(226, 534, 283, 61, L("Стандартный", "Default"))) hat = jacket = 0;
        if (Button(562, 534, 466, 61, open ? L("Надеть", "Wear") : L("Только примерка", "Preview only"), open) && open)
        {
            Save("lanHead", hat);
            Save("lanJacket", jacket);
            PlayerPrefs.Save();
            Show(Page.Lobby);
        }
    }

    void DrawOutfit()
    {
        if (Ev.type != EventType.Repaint || SpineData.Instance == null) return;
        var asset = SpineData.Instance.dataFireman;
        if (asset == null) return;
        if (preview == null) preview = new Spine.Skeleton(asset.GetSkeletonData(false));
        preview.SetToSetupPose();
        Skins.All[hat].SetHead(preview);
        Skins.All[jacket].SetBody(preview);
        Skins.All[0].SetJetPack(preview, Vars.getObjetShopStep("upgrade_jetpack"));
        var idle = preview.Data.FindAnimation("Idle");
        if (idle != null) idle.Apply(preview, Now, true);
        preview.UpdateWorldTransform();
        float left = 10000, right = -10000, bottom = 10000, top = -10000;
        foreach (var slot in preview.DrawOrder)
        {
            var region = slot.Attachment as Spine.RegionAttachment;
            if (region == null || region.Name == "blank") continue;
            region.ComputeVertices(0, 0, slot.Bone, vertices);
            for (int i = 0; i < 8; i += 2)
            {
                left = Mathf.Min(left, vertices[i]);
                right = Mathf.Max(right, vertices[i]);
                bottom = Mathf.Min(bottom, vertices[i + 1]);
                top = Mathf.Max(top, vertices[i + 1]);
            }
        }
        if (top <= bottom || right <= left) return;
        float scale = Mathf.Min(230 / (right - left), 263 / (top - bottom));
        var original = GUI.matrix;
        try
        {
            foreach (var slot in preview.DrawOrder)
            {
                var part = slot.Attachment as Spine.RegionAttachment;
                if (part == null || part.Name == "blank") continue;
                part.ComputeVertices(0, 0, slot.Bone, vertices);
                // Packed atlas entries may be rotated. Match the three UV
                // corners to their posed vertices before drawing the quad.
                var uv = part.UVs;
                int tl = 0, tr = 0, bl = 0;
                for (int i = 2; i < 8; i += 2)
                {
                    if (uv[i] + uv[i+1] < uv[tl] + uv[tl+1]) tl = i;
                    if (uv[i] - uv[i+1] > uv[tr] - uv[tr+1]) tr = i;
                    if (uv[i] - uv[i+1] < uv[bl] - uv[bl+1]) bl = i;
                }
                var matrix = Matrix4x4.identity;
                matrix.m00 = (vertices[tr] - vertices[tl]) * scale;
                matrix.m10 = (vertices[tl+1] - vertices[tr+1]) * scale;
                matrix.m01 = (vertices[bl] - vertices[tl]) * scale;
                matrix.m11 = (vertices[tl+1] - vertices[bl+1]) * scale;
                matrix.m03 = 366 + (vertices[tl] - (left + right) * .5f) * scale;
                matrix.m13 = 345 - (vertices[tl+1] - (bottom + top) * .5f) * scale;
                GUI.matrix = original * matrix;
                GUI.DrawTextureWithTexCoords(new Rect(0, 0, 1, 1), asset.atlasAsset.material.mainTexture,
                    new Rect(uv[tl], 1 - uv[bl+1], uv[tr] - uv[tl], uv[bl+1] - uv[tl+1]));
            }
        }
        finally { GUI.matrix = original; }
    }
}
