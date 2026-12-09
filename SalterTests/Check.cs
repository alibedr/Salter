using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SalterTests
{
    public sealed class CheckFailedException : Exception
    {
        public CheckFailedException(string message) : base(message) { }
    }

    /// <summary>Basit doğrulamalar.</summary>
    public static class Check
    {
        public static void True(bool condition, string message)
        {
            if (!condition) throw new CheckFailedException(message);
        }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new CheckFailedException(what + ": beklenen <" + expected + ">, gelen <" + actual + ">");
        }

        public static void Near(double expected, double? actual, double tolerance, string what)
        {
            if (!actual.HasValue || Math.Abs(expected - actual.Value) > tolerance)
                throw new CheckFailedException(what + ": beklenen ≈" + expected + ", gelen <" + (actual.HasValue ? actual.Value.ToString() : "null") + ">");
        }

        public static void Null(object value, string what)
        {
            if (value != null) throw new CheckFailedException(what + ": null bekleniyordu, gelen <" + value + ">");
        }

        public static void NotNull(object value, string what)
        {
            if (value == null) throw new CheckFailedException(what + ": null olmamalıydı");
        }

        public static void Contains(string expectedPart, string actual, string what)
        {
            if (actual == null || actual.IndexOf(expectedPart, StringComparison.OrdinalIgnoreCase) < 0)
                throw new CheckFailedException(what + ": <" + expectedPart + "> içermeliydi, gelen <" + actual + ">");
        }

        public static void SameBytes(byte[] expected, byte[] actual, string what)
        {
            if (expected == null || actual == null) throw new CheckFailedException(what + ": veri yok");
            if (expected.Length != actual.Length)
                throw new CheckFailedException(what + ": boyut farklı (beklenen " + expected.Length + ", gelen " + actual.Length + ")"
                    + " gelen: " + BitConverter.ToString(actual));
            for (int i = 0; i < expected.Length; i++)
                if (expected[i] != actual[i]) throw new CheckFailedException(what + ": " + i + ". bayt farklı; gelen: " + BitConverter.ToString(actual));
        }

        /// <summary>Verilen iş T türünde (ya da ondan türeyen) bir hata fırlatmalı.</summary>
        public static T Throws<T>(Action action, string what) where T : Exception
        {
            try { action(); }
            catch (T ex) { return ex; }
            catch (Exception ex) { throw new CheckFailedException(what + ": beklenen " + typeof(T).Name + ", gelen " + ex.GetType().Name + " (" + ex.Message + ")"); }
            throw new CheckFailedException(what + ": " + typeof(T).Name + " bekleniyordu, hata yok");
        }

        public static async Task<T> ThrowsAsync<T>(Func<Task> action, string what) where T : Exception
        {
            try { await action(); }
            catch (T ex) { return ex; }
            catch (Exception ex) { throw new CheckFailedException(what + ": beklenen " + typeof(T).Name + ", gelen " + ex.GetType().Name + " (" + ex.Message + ")"); }
            throw new CheckFailedException(what + ": " + typeof(T).Name + " bekleniyordu, hata yok");
        }

        /// <summary>Koşul gerçekleşene kadar bekler (zamanlamaya bağlı testler için).</summary>
        public static async Task Eventually(Func<bool> condition, int timeoutMs, string what)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (condition()) return;
                await Task.Delay(20);
            }
            if (!condition()) throw new CheckFailedException(what + ": " + timeoutMs + " ms içinde gerçekleşmedi");
        }
    }
}
