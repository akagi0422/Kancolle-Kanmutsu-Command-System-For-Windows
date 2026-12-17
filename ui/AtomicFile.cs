using System;
using System.IO;
using System.Linq;

namespace Kcs
{
    // One file at a time. The caller owns the lock and rollback across related files.
    internal static class AtomicFile
    {
        internal static void Verify(string path, byte[] expected, string message)
        {
            if (expected == null ? File.Exists(path) : !File.Exists(path) ||
                new FileInfo(path).Length != expected.Length || !File.ReadAllBytes(path).SequenceEqual(expected))
                throw new IOException(message);
        }

        internal static void Write(string path, byte[] bytes, Action verify = null, bool backup = false)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                bool exists = File.Exists(path);
                if (verify != null) verify();
                if (exists) File.Replace(temp, path, backup ? path + ".bak" : null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
