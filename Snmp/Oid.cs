using System;
using System.Globalization;
using System.Linq;

namespace Salter.Snmp
{
    /// <summary>Değişmez SNMP nesne tanımlayıcısı (ör. 1.3.6.1.4.1.21317.1.3.2.2.2.1.2.0).</summary>
    public sealed class Oid : IEquatable<Oid>, IComparable<Oid>
    {
        private readonly uint[] _arcs;

        public Oid(uint[] arcs)
        {
            if (arcs == null) throw new ArgumentNullException("arcs");
            _arcs = (uint[])arcs.Clone();
        }

        public uint[] Arcs { get { return (uint[])_arcs.Clone(); } }

        public int Length { get { return _arcs.Length; } }

        /// <summary>"1.3.6.1…" ya da ".1.3.6.1…" biçimindeki metni çözer. Geçersizse <see cref="FormatException"/>.</summary>
        public static Oid Parse(string text)
        {
            Oid oid;
            string error;
            if (!TryParse(text, out oid, out error)) throw new FormatException(error);
            return oid;
        }

        public static bool TryParse(string text, out Oid oid, out string error)
        {
            oid = null;
            error = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "OID boş";
                return false;
            }
            string trimmed = text.Trim();
            if (trimmed.StartsWith(".", StringComparison.Ordinal)) trimmed = trimmed.Substring(1);
            string[] parts = trimmed.Split('.');
            if (parts.Length < 2)
            {
                error = "OID en az iki parçalı olmalı: " + text;
                return false;
            }
            var arcs = new uint[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                uint value;
                if (parts[i].Length == 0 || !uint.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out value))
                {
                    error = "OID'de geçersiz parça (" + (i + 1) + ". parça): " + text;
                    return false;
                }
                arcs[i] = value;
            }
            if (arcs[0] > 2 || (arcs[0] < 2 && arcs[1] > 39))
            {
                error = "OID 0, 1 ya da 2 ile başlamalı: " + text;
                return false;
            }
            oid = new Oid(arcs);
            return true;
        }

        public bool StartsWith(Oid prefix)
        {
            if (prefix == null || prefix._arcs.Length > _arcs.Length) return false;
            for (int i = 0; i < prefix._arcs.Length; i++)
                if (_arcs[i] != prefix._arcs[i]) return false;
            return true;
        }

        public override string ToString()
        {
            return string.Join(".", _arcs.Select(a => a.ToString(CultureInfo.InvariantCulture)));
        }

        public bool Equals(Oid other)
        {
            if (ReferenceEquals(other, null)) return false;
            if (ReferenceEquals(this, other)) return true;
            if (other._arcs.Length != _arcs.Length) return false;
            for (int i = 0; i < _arcs.Length; i++)
                if (_arcs[i] != other._arcs[i]) return false;
            return true;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as Oid);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = 17;
                foreach (uint a in _arcs) hash = hash * 31 + (int)a;
                return hash;
            }
        }

        /// <summary>Sözlük sırası (GETNEXT sırası).</summary>
        public int CompareTo(Oid other)
        {
            if (ReferenceEquals(other, null)) return 1;
            int n = Math.Min(_arcs.Length, other._arcs.Length);
            for (int i = 0; i < n; i++)
            {
                if (_arcs[i] != other._arcs[i]) return _arcs[i] < other._arcs[i] ? -1 : 1;
            }
            return _arcs.Length.CompareTo(other._arcs.Length);
        }

        public static bool operator ==(Oid a, Oid b)
        {
            if (ReferenceEquals(a, null)) return ReferenceEquals(b, null);
            return a.Equals(b);
        }

        public static bool operator !=(Oid a, Oid b)
        {
            return !(a == b);
        }
    }
}
