namespace Mrocks.Core.Model
{
    using System;

    /// <summary>
    /// 3 次元の整数。セル座標とセル数サイズの両方に使う。設計 02 §1.2。
    /// </summary>
    [Serializable]
    public struct Int3 : IEquatable<Int3>
    {
        public int X;
        public int Y;
        public int Z;

        public Int3(int x, int y, int z) { X = x; Y = y; Z = z; }

        public static readonly Int3 Zero = new Int3(0, 0, 0);

        public static Int3 operator +(Int3 a, Int3 b) => new Int3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

        public static Int3 operator -(Int3 a, Int3 b) => new Int3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

        public static bool operator ==(Int3 a, Int3 b) => a.Equals(b);

        public static bool operator !=(Int3 a, Int3 b) => !a.Equals(b);

        public bool Equals(Int3 other) => X == other.X && Y == other.Y && Z == other.Z;

        public override bool Equals(object obj) => obj is Int3 other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(X, Y, Z);

        public override string ToString() => $"({X},{Y},{Z})";
    }
}
