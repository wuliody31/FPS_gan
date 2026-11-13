using UnityEngine;
using FPSGan.Gameplay;

/// <summary>数值检查 Ballistics.Deviate：各个朝向下最大偏角都不超过上限，且两个垂直方向都有散布。</summary>
public static class CheckSpread
{
    public static string Run()
    {
        var sb = new System.Text.StringBuilder();
        var dirs = new[] { Vector3.forward, Vector3.right, new Vector3(1f, 0.2f, -1f) };
        foreach (var d in dirs)
        {
            Vector3 n = d.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, n).normalized;
            Vector3 up = Vector3.Cross(n, side);
            float maxAngle = 0f, maxYaw = 0f, maxPitch = 0f;
            for (int i = 0; i < 4000; i++)
            {
                Vector3 v = Ballistics.Deviate(d, 3.5f);
                maxAngle = Mathf.Max(maxAngle, Vector3.Angle(n, v));
                maxYaw = Mathf.Max(maxYaw, Mathf.Abs(Mathf.Asin(Vector3.Dot(v, side)) * Mathf.Rad2Deg));
                maxPitch = Mathf.Max(maxPitch, Mathf.Abs(Mathf.Asin(Vector3.Dot(v, up)) * Mathf.Rad2Deg));
            }
            sb.Append($"dir={d} maxAngle={maxAngle:F2} maxYaw={maxYaw:F2} maxPitch={maxPitch:F2}; ");
        }
        return sb.ToString();
    }
}
