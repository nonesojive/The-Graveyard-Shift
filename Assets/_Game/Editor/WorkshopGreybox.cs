using GraveyardShift.Data;
using UnityEngine;

namespace GraveyardShift.EditorTools
{
    /// <summary>
    /// Workshop Row's greybox (map rework, piece 6, 2026-12-09): the nail press's stone smithy, the coffin bench's open shed
    /// and the coffin yard along the back. The buildings stand round the layout's station spots in the station's own frame
    /// (local +Z is the open front). Roofs have no colliders: nothing lands or walks on them.
    /// </summary>
    public static class WorkshopGreybox
    {
        public static void Build(Transform root, MapLayout.DistrictEntry e)
        {
            var stone = DistrictGreybox.Mat("M_Greybox_Headstone", new Color(0.62f, 0.60f, 0.72f));
            var wood = DistrictGreybox.Mat("M_Greybox_CraneWood", new Color(0.50f, 0.34f, 0.20f));
            var logs = DistrictGreybox.Mat("M_Greybox_LogStack", new Color(0.62f, 0.45f, 0.28f));
            var roof = DistrictGreybox.Mat("M_Greybox_WorkshopRoof", new Color(0.24f, 0.25f, 0.40f));
            var coffin = DistrictGreybox.Mat("M_Greybox_Coffin", new Color(0.40f, 0.24f, 0.34f));
            var lantern = DistrictKit.Materials().lanternGlow;

            foreach (var st in e.stations)
            {
                bool press = st.stationId == "nailpress";
                var t = QuarryGreybox.Child(root, press ? "Smithy" : "CarpentersShed", st.position, st.yaw);
                if (press) Smithy(t, stone, roof);
                else Shed(t, wood, logs, stone, roof);
                foreach (float x in new[] { -3f, 3f }) QuarryGreybox.Box(t, "Lantern", new Vector3(x, 2.5f, 2.9f), new Vector3(0.35f, 0.5f, 0.35f), lantern, false);
                MineGreybox.Pool(t, new Vector3(0f, 0.04f, 3.4f), 8f);
            }

            // The coffin yard: lying stacks in front, a row stood up against the back fence.
            var yard = QuarryGreybox.Child(root, "CoffinYard", Vector3.zero, 0f);
            for (int i = 0; i < 6; i++)
                for (int k = 0; k < 2 + i % 2; k++)
                    QuarryGreybox.Box(yard, "CoffinStack", new Vector3(81.5f + 3.8f * i, 0.25f + 0.52f * k, -24.2f), new Vector3(1f, 0.5f, 2.2f), coffin, true);
            for (int i = 0; i < 11; i++)
                QuarryGreybox.Box(yard, "StandingCoffin", new Vector3(81f + 2f * i, 1.15f, -28.2f), new Vector3(1f, 2.2f, 0.5f), coffin, true, Quaternion.Euler(8f, 0f, 0f));
        }

        static void Smithy(Transform t, Material stone, Material roof)
        {
            QuarryGreybox.Box(t, "BackWall", new Vector3(0f, 1.7f, -2.4f), new Vector3(7.3f, 3.4f, 0.5f), stone, true);
            foreach (float x in new[] { -3.4f, 3.4f }) QuarryGreybox.Box(t, "SideWall", new Vector3(x, 1.7f, 0f), new Vector3(0.5f, 3.4f, 4.6f), stone, true);
            QuarryGreybox.Box(t, "Lintel", new Vector3(0f, 3.15f, 2.2f), new Vector3(7.3f, 0.5f, 0.5f), stone, false);
            QuarryGreybox.Box(t, "Chimney", new Vector3(-2.2f, 3.8f, -2.2f), new Vector3(1.5f, 7.6f, 1.5f), stone, true);
            Roof(t, 7.8f, 5.6f, 3.4f, roof);
        }

        static void Shed(Transform t, Material wood, Material logs, Material metal, Material roof)
        {
            foreach (float x in new[] { -3.8f, 3.8f })
                foreach (float z in new[] { -2.2f, 2.5f }) QuarryGreybox.Box(t, "Post", new Vector3(x, 1.6f, z), new Vector3(0.35f, 3.2f, 0.35f), wood, true);
            QuarryGreybox.Box(t, "ToolWall", new Vector3(0f, 1.5f, -2.2f), new Vector3(7.3f, 3f, 0.2f), wood, true);
            for (int i = 0; i < 5; i++) QuarryGreybox.Box(t, "Tool", new Vector3(-2f + i, 2f, -2.05f), new Vector3(i % 2 == 0 ? 0.2f : 0.7f, i % 2 == 0 ? 0.9f : 0.25f, 0.1f), metal, false);
            QuarryGreybox.Box(t, "LogPile", new Vector3(-5.4f, 0.6f, -0.6f), new Vector3(1.8f, 1.2f, 3f), logs, true);
            Roof(t, 8.6f, 5.6f, 3.2f, roof);
        }

        /// <summary>A pitched roof, its ridge running from the open front to the back.</summary>
        static void Roof(Transform t, float width, float depth, float eaves, Material mat)
        {
            const float pitch = 25f;
            float half = width * 0.5f, rise = half * Mathf.Tan(pitch * Mathf.Deg2Rad);
            foreach (float side in new[] { -1f, 1f })
                QuarryGreybox.Box(t, "Roof", new Vector3(side * half * 0.5f, eaves + rise * 0.5f, 0.1f), new Vector3(half / Mathf.Cos(pitch * Mathf.Deg2Rad), 0.25f, depth), mat, false, Quaternion.Euler(0f, 0f, -side * pitch));
        }
    }
}
