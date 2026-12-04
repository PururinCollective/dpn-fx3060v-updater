// SPDX-License-Identifier: GPL-2.0-only

/*
 * DPN-FX3060V updater.
 * Entry point. Load the embedded libraries (SSH.NET) from the executable
 * and open the main window.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace dpn_fx3060v_updater
{
    internal static class Program
    {
        static Program()
        {
            // Single binary: the referenced libraries (Renci.SshNet.dll) are
            // embedded as resources and loaded from memory. This runs before
            // any type that uses them is loaded, on .NET Framework and on Mono.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbedded;
        }

        static readonly Dictionary<string, Assembly> loaded =
            new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        static Assembly ResolveEmbedded(object sender, ResolveEventArgs args)
        {
            var name = new AssemblyName(args.Name).Name + ".dll";
            lock (loaded)
            {
                // Load each library once, so its types keep one identity.
                Assembly asm;
                if (loaded.TryGetValue(name, out asm))
                    return asm;

                var self = typeof(Program).Assembly;
                foreach (var res in self.GetManifestResourceNames())
                {
                    if (!string.Equals(res, name, StringComparison.OrdinalIgnoreCase))
                        continue;
                    using (var s = self.GetManifestResourceStream(res))
                    using (var ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        asm = Assembly.Load(ms.ToArray());
                    }
                    loaded[name] = asm;
                    return asm;
                }
            }
            return null;
        }

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            Run();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Run()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new frmMain());
        }
    }
}
