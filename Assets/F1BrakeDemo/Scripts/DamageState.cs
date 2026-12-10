/// <summary>F1 车损四级：撞击速度分档后的整车状态。</summary>
public enum DamageState
{
    None = 0,      // 完好
    Warning = 1,   // 警告：擦碰，仅提示
    Minor = 2,     // 轻微损坏：擦痕 + 轻微性能损失
    Major = 3,     // 中等损坏：变形 / 部件脱落 / 冒烟
    Terminal = 4   // 完全损坏：失去动力、退赛
}
