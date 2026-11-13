using UnityEngine;

namespace FPSGan.Gameplay
{
    public static class Ballistics
    {
        /// <summary>
        /// 在以 dir 为轴的圆锥内随机偏转，最大偏角 maxDeg（度）。返回单位向量。
        /// 必须以瞄准方向为基准来转：直接绕世界 X / Y 轴转的话，朝世界 X 轴方向开火时俯仰散布会消失。
        /// </summary>
        public static Vector3 Deviate(Vector3 dir, float maxDeg)
        {
            if (dir.sqrMagnitude < 1e-8f) return Vector3.forward;
            if (maxDeg <= 0f) return dir.normalized;
            Vector2 e = Random.insideUnitCircle * maxDeg;
            return Quaternion.LookRotation(dir) * Quaternion.Euler(e.y, e.x, 0f) * Vector3.forward;
        }
    }
}
