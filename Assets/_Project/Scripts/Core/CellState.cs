namespace Mine3D.Core
{
    /// <summary>プレイヤーから見たセルの状態。</summary>
    public enum CellState
    {
        /// <summary>未開封。</summary>
        Hidden,

        /// <summary>開封済み。</summary>
        Revealed,

        /// <summary>未開封で、旗（地雷の目印）が立っている。</summary>
        Flagged,
    }

    /// <summary>ゲーム全体の進行状態。</summary>
    public enum GameStatus
    {
        /// <summary>まだ 1 マスも開けていない（地雷は未配置）。</summary>
        Ready,

        /// <summary>プレイ中。</summary>
        Playing,

        /// <summary>地雷以外のセルをすべて開けた。</summary>
        Won,

        /// <summary>地雷を開けてしまった。</summary>
        Lost,
    }
}
