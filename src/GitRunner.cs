using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Twigline
{
    public class GitResult
    {
        public int ExitCode;
        public string Out = "";
        public string Err = "";
        public bool Ok { get { return ExitCode == 0; } }
        public string Message
        {
            get
            {
                string m = (Err.Trim() + "\n" + Out.Trim()).Trim();
                if (m.Contains("Host key verification failed"))
                    m += "\n\nThis computer has not connected to that SSH server before. Run \"ssh -T git@<server>\" once in a terminal, check the fingerprint and accept it, then try again.";
                return m.Length > 0 ? m : "git exited with code " + ExitCode + ".";
            }
        }
    }

    public class GitException : Exception
    {
        public GitException(string message) : base(message) { }
    }

    /// <summary>Runs git without opening a window.</summary>
    public static class GitRunner
    {
        /// <summary>The signed-in profile; all git operations run on its behalf.</summary>
        public static volatile Profile Current;

        public static Task<GitResult> RunAsync(string cwd, CancellationToken ct, params string[] args)
        {
            return Task.Run(() => Run(cwd, ct, new UTF8Encoding(false), args));
        }

        /// <summary>One character per byte, so that text in any encoding survives a round trip.</summary>
        public static readonly Encoding Bytes = Encoding.GetEncoding(28591);

        public static Task<GitResult> RunBytesAsync(string cwd, CancellationToken ct, params string[] args)
        {
            return Task.Run(() => Run(cwd, ct, Bytes, args));
        }

        public static Task<GitResult> RunBytesAsync(string cwd, params string[] args)
        {
            return RunBytesAsync(cwd, CancellationToken.None, args);
        }

        public static Task<GitResult> RunAsync(string cwd, params string[] args)
        {
            return RunAsync(cwd, CancellationToken.None, args);
        }

        /// <param name="env">Environment variables only for this command.</param>
        public static Task<GitResult> RunAsync(string cwd, IDictionary<string, string> env, params string[] args)
        {
            return Task.Run(() => Run(cwd, CancellationToken.None, new UTF8Encoding(false), args, env));
        }

        /// <param name="input">What git reads from its standard input.</param>
        public static Task<GitResult> RunAsync(string cwd, CancellationToken ct, string input, IDictionary<string, string> env, params string[] args)
        {
            return Task.Run(() => Run(cwd, ct, new UTF8Encoding(false), args, env, input));
        }

        static readonly string[] PathCommands = { "add", "reset", "restore", "rm", "checkout", "diff", "show" };

        static GitResult Run(string cwd, CancellationToken ct, Encoding output, string[] args, IDictionary<string, string> more = null, string input = null)
        {
            bool literal = Array.IndexOf(PathCommands, args[0]) >= 0;
            var sb = new StringBuilder("--no-pager " + (literal ? "--literal-pathspecs " : "") + "-c core.quotepath=false -c color.ui=false");
            foreach (string a in args) sb.Append(' ').Append(Quote(a));

            var psi = new ProcessStartInfo("git", sb.ToString())
            {
                WorkingDirectory = cwd,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = output,
                StandardErrorEncoding = new UTF8Encoding(false)
            };
            var env = psi.EnvironmentVariables;
            env["GIT_TERMINAL_PROMPT"] = "0";
            env["GIT_EDITOR"] = "true";
            env["GIT_MERGE_AUTOEDIT"] = "no";
            env["GIT_OPTIONAL_LOCKS"] = "0";
            env["LC_ALL"] = "C.UTF-8";
            Profile who = Current;
            if (who != null)
            {
                env["GIT_AUTHOR_NAME"] = env["GIT_COMMITTER_NAME"] = who.Name;
                env["GIT_AUTHOR_EMAIL"] = env["GIT_COMMITTER_EMAIL"] = who.Email;
                if (who.SshKey != "") env.Remove("GIT_SSH_COMMAND");
            }
            if (more != null)
                foreach (var v in more) env[v.Key] = v.Value;

            using (var p = new Process { StartInfo = psi })
            {
                try { p.Start(); }
                catch (Win32Exception)
                {
                    if (!Directory.Exists(cwd)) throw new GitException("Folder not found: " + cwd);
                    throw new GitException("Could not run git. Install " + (Path.DirectorySeparatorChar == '/' ? "it with \"sudo apt install git\"" : "Git for Windows (https://git-scm.com/download/win)") + " and restart Twigline.");
                }
                using (ct.Register(() => KillTree(p)))
                {
                    if (input != null) Feed(p.StandardInput.BaseStream, input);
                    p.StandardInput.Close();
                    Task<string> o = p.StandardOutput.ReadToEndAsync();
                    Task<string> e = p.StandardError.ReadToEndAsync();
                    p.WaitForExit();
                    var r = new GitResult { ExitCode = p.ExitCode, Out = o.Result, Err = e.Result };
                    if (ct.IsCancellationRequested) throw new GitException("Operation cancelled.");
                    return r;
                }
            }
        }

        static void Feed(Stream to, string text)
        {
            byte[] b = new UTF8Encoding(false).GetBytes(text);
            try
            {
                to.Write(b, 0, b.Length);
                to.Flush();
            }
            catch (IOException) { }
        }

        static void KillTree(Process p)
        {
            try
            {
#if NET
                p.Kill(true);
#else
                var k = new ProcessStartInfo("taskkill", "/T /F /PID " + p.Id) { CreateNoWindow = true, UseShellExecute = false };
                using (Process.Start(k)) { }
#endif
            }
            catch (Exception) { }
        }

        /// <summary>Quotes a single argument according to the CommandLineToArgvW rules.</summary>
        static string Quote(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return a;
            var sb = new StringBuilder("\"");
            int bs = 0;
            foreach (char c in a)
            {
                if (c == '\\') { bs++; continue; }
                if (c == '"') sb.Append('\\', bs * 2 + 1);
                else sb.Append('\\', bs);
                bs = 0;
                sb.Append(c);
            }
            sb.Append('\\', bs * 2).Append('"');
            return sb.ToString();
        }
    }
}
