using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace TufMonitor.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    public sealed class SkipException : Exception
    {
        public SkipException(string message) : base(message) { }
    }

    public static class Assert
    {
        public static void True(bool condition, string message = null)
        {
            if (!condition) throw new Exception(message ?? "Condition attendue vraie.");
        }

        public static void False(bool condition, string message = null)
        {
            if (condition) throw new Exception(message ?? "Condition attendue fausse.");
        }

        public static void Equal<T>(T expected, T actual, string message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception((message ?? "Valeurs différentes") + " — attendu : « " + expected + " », obtenu : « " + actual + " ».");
            }
        }

        public static void NotEqual<T>(T unexpected, T actual, string message = null)
        {
            if (EqualityComparer<T>.Default.Equals(unexpected, actual))
            {
                throw new Exception((message ?? "Valeur inattendue") + " : « " + actual + " ».");
            }
        }

        public static void Null(object value, string message = null)
        {
            if (value != null) throw new Exception((message ?? "Valeur nulle attendue") + " — obtenu : « " + value + " ».");
        }

        public static void NotNull(object value, string message = null)
        {
            if (value == null) throw new Exception(message ?? "Valeur non nulle attendue.");
        }

        public static void Contains(string expectedSubstring, string actual, string message = null)
        {
            if (actual == null || actual.IndexOf(expectedSubstring, StringComparison.Ordinal) < 0)
            {
                throw new Exception((message ?? "Sous-chaîne absente") + " : « " + expectedSubstring + " » dans « " + actual + " ».");
            }
        }

        public static void DoesNotContain(string unexpectedSubstring, string actual, string message = null)
        {
            if (actual != null && actual.IndexOf(unexpectedSubstring, StringComparison.Ordinal) >= 0)
            {
                throw new Exception((message ?? "Sous-chaîne inattendue") + " : « " + unexpectedSubstring + " » dans « " + actual + " ».");
            }
        }

        public static void Close(double expected, double? actual, double tolerance = 1e-6, string message = null)
        {
            if (!actual.HasValue) throw new Exception((message ?? "Valeur absente") + " — attendu : " + expected.ToString(CultureInfo.InvariantCulture) + ".");
            if (Math.Abs(expected - actual.Value) > tolerance)
            {
                throw new Exception((message ?? "Valeur approchée attendue") + " — attendu : " + expected.ToString(CultureInfo.InvariantCulture) + " ± " + tolerance.ToString(CultureInfo.InvariantCulture) + ", obtenu : " + actual.Value.ToString(CultureInfo.InvariantCulture) + ".");
            }
        }

        public static void InRange(double actual, double minimum, double maximum, string message = null)
        {
            if (double.IsNaN(actual) || actual < minimum || actual > maximum)
            {
                throw new Exception((message ?? "Valeur hors plage") + " — " + actual.ToString(CultureInfo.InvariantCulture) + " n’est pas dans [" + minimum.ToString(CultureInfo.InvariantCulture) + ", " + maximum.ToString(CultureInfo.InvariantCulture) + "].");
            }
        }

        public static void SequenceEqual<T>(IEnumerable<T> expected, IEnumerable<T> actual, string message = null)
        {
            List<T> e = expected.ToList();
            List<T> a = actual.ToList();
            if (e.Count != a.Count || !e.SequenceEqual(a))
            {
                throw new Exception((message ?? "Séquences différentes") + " — attendu : [" + string.Join(", ", e) + "], obtenu : [" + string.Join(", ", a) + "].");
            }
        }

        public static void Empty<T>(IEnumerable<T> collection, string message = null)
        {
            if (collection == null) throw new Exception(message ?? "Collection nulle.");
            if (collection.Any()) throw new Exception((message ?? "Collection vide attendue") + " — " + collection.Count() + " élément(s).");
        }

        public static TException Throws<TException>(Action action, string message = null) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException ex)
            {
                return ex;
            }
            throw new Exception(message ?? "Exception " + typeof(TException).Name + " attendue.");
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            CultureInfo.CurrentCulture = fr;
            CultureInfo.CurrentUICulture = fr;
            string filter = args.Length > 0 ? args[0] : null;

            Console.WriteLine("TUF Monitor — suite de tests");
            Console.WriteLine("Cadre : .NET Framework " + Environment.Version + " · " + IntPtr.Size * 8 + " bits · culture " + CultureInfo.CurrentCulture.Name);
            Console.WriteLine();

            var tests = new List<MethodInfo>();
            foreach (Type type in typeof(Program).Assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (method.GetCustomAttribute<TestAttribute>() == null) continue;
                    if (filter != null && (type.Name + "." + method.Name).IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    tests.Add(method);
                }
            }
            tests = tests.OrderBy(m => m.DeclaringType.FullName, StringComparer.Ordinal).ThenBy(m => m.MetadataToken).ToList();

            int passed = 0, failed = 0, skipped = 0;
            string currentType = null;
            var total = Stopwatch.StartNew();
            foreach (MethodInfo method in tests)
            {
                if (method.DeclaringType.Name != currentType)
                {
                    currentType = method.DeclaringType.Name;
                    Console.WriteLine("[" + currentType + "]");
                }
                var one = Stopwatch.StartNew();
                try
                {
                    object instance = method.IsStatic ? null : Activator.CreateInstance(method.DeclaringType);
                    method.Invoke(instance, null);
                    passed++;
                    Console.WriteLine("  PASS  " + method.Name + " (" + one.ElapsedMilliseconds + " ms)");
                }
                catch (TargetInvocationException tie) when (tie.InnerException is SkipException)
                {
                    skipped++;
                    Console.WriteLine("  SKIP  " + method.Name + " — " + tie.InnerException.Message);
                }
                catch (Exception ex)
                {
                    Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                    failed++;
                    Console.WriteLine("  FAIL  " + method.Name + " — " + inner.Message);
                    if (!(inner is Exception && inner.Message.StartsWith("Assert", StringComparison.Ordinal)))
                    {
                        string[] stack = (inner.StackTrace ?? string.Empty).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        foreach (string frame in stack.Take(4)) Console.WriteLine("        " + frame.Trim());
                    }
                }
            }

            total.Stop();
            Console.WriteLine();
            Console.WriteLine("Résultat : " + passed + " réussis, " + failed + " échoués, " + skipped + " ignorés sur " + tests.Count + " tests (" + total.ElapsedMilliseconds + " ms).");
            if (tests.Count == 0)
            {
                Console.WriteLine("Aucun test exécuté.");
                return 2;
            }
            return failed == 0 ? 0 : 1;
        }
    }
}
