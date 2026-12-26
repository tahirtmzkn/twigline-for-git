using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace Twigline
{
    public enum Ink { Keyword, Text, Comment, Number }

    /// <summary>A colored part of a line. The position does not count the +/- at the start.</summary>
    public struct Token
    {
        public int Start, Length;
        public Ink Ink;
    }

    /// <summary>
    /// Colors keywords, texts, comments and numbers. This is only a rough reading of the code: whatever is not certain stays plain.
    /// </summary>
    public class Syntax
    {
        const int MaxLength = 2000;    // longer lines are generated code; coloring them is slow and helps nobody
        const int InTag = -1;          // state of a line that starts inside a tag; 0: plain code, n: inside block n - 1

        static readonly Brush[] Brushes = { Palette.Brush("#8FB8F5"), Palette.Brush("#E6B98A"), Palette.Brush("#A9B0BD"), Palette.Brush("#B9D4A0") };
        public static Brush BrushOf(Ink ink) { return Brushes[(int)ink]; }

        /// <summary>Something that can go on over several lines.</summary>
        class Block
        {
            public string Open, Close;
            public Ink Ink = Ink.Comment;
        }

        string[] comments = { };       // from here to the end of the line
        Block[] blocks = { };
        string quotes = "\"'";
        char escape = '\\';
        HashSet<string> words;         // null: numbers are not colored either
        Regex lead;                    // colored like a keyword at the start of a line
        bool loose;                    // text without quotes: a comment needs a space before it, and an apostrophe is not a quote
        bool markup;                   // XML and HTML

        // ---------- Languages ----------

        static readonly Block Star = new Block { Open = "/*", Close = "*/" };
        static readonly Block Template = new Block { Open = "`", Close = "`", Ink = Ink.Text };
        static readonly Block Quotes3 = new Block { Open = "\"\"\"", Close = "\"\"\"", Ink = Ink.Text }, Single3 = new Block { Open = "'''", Close = "'''", Ink = Ink.Text };
        static readonly Regex Hash = new Regex(@"^\s*#\s*[a-z]+");   // #include, #region

        static HashSet<string> Words(string s, bool ignoreCase = false)
        {
            return new HashSet<string>(s.Split(' '), ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        }

        const string Common = "break case catch class const continue default do else enum false finally for if import interface new null private protected public return static super switch this throw true try while ";

        static readonly Dictionary<string, Syntax> ByName = Languages();

        static Dictionary<string, Syntax> Languages()
        {
            var d = new Dictionary<string, Syntax>(StringComparer.OrdinalIgnoreCase);
            Action<string, Syntax> add = (names, s) => { foreach (string n in names.Split(' ')) d[n] = s; };
            var slashes = new[] { "//" };
            var hash = new[] { "#" };

            add(".cs", new Syntax { comments = slashes, blocks = new[] { Star, Quotes3, new Block { Open = "@\"", Close = "\"", Ink = Ink.Text } }, lead = Hash,
                words = Words(Common + "abstract as async await base bool byte char checked decimal delegate double event explicit extern fixed float foreach get goto implicit in int internal is lock long nameof namespace object operator out override params partial readonly record ref sbyte sealed set short sizeof stackalloc string struct typeof uint ulong unchecked unsafe ushort using value var virtual void volatile when where yield") });
            add(".c .h .cpp .cc .cxx .hpp .hh .hxx .ino .m .mm", new Syntax { comments = slashes, blocks = new[] { Star }, lead = Hash,
                words = Words(Common + "alignas alignof asm auto bool char char16_t char32_t concept consteval constexpr constinit const_cast co_await co_return co_yield decltype delete double dynamic_cast explicit export extern final float friend goto inline int int8_t int16_t int32_t int64_t long mutable namespace noexcept nullptr operator override register reinterpret_cast requires restrict short signed size_t sizeof static_assert static_cast struct template thread_local typedef typeid typename uint8_t uint16_t uint32_t uint64_t union unsigned using virtual void volatile wchar_t NULL") });
            add(".java .kt .kts .scala .groovy .gradle .dart", new Syntax { comments = slashes, blocks = new[] { Star, Quotes3 },
                words = Words(Common + "abstract as assert async await boolean by byte char companion data def double extends extension external final float fun implements in init inline instanceof int internal is lateinit late long mixin mutable native object open operator out override package record required sealed short strictfp suspend synchronized throws transient typealias val var void volatile when with yield") });
            add(".js .jsx .mjs .cjs .ts .tsx .mts .cts", new Syntax { comments = slashes, blocks = new[] { Star, Template },
                words = Words(Common + "abstract any as async await boolean debugger declare delete export extends from function get implements in instanceof is keyof let module namespace never number of package readonly satisfies set string symbol type typeof undefined unknown var void with yield") });
            add(".go", new Syntax { comments = slashes, blocks = new[] { Star, Template },
                words = Words("any bool break byte case chan complex64 complex128 const continue default defer else error fallthrough false float32 float64 for func go goto if import int int8 int16 int32 int64 interface iota map nil package range return rune select string struct switch true type uint uint8 uint16 uint32 uint64 uintptr var") });
            add(".rs", new Syntax { comments = slashes, blocks = new[] { Star }, quotes = "\"",   // 'a is a lifetime
                words = Words("as async await bool break char const continue crate dyn else enum extern f32 f64 false fn for i8 i16 i32 i64 i128 if impl in isize let loop match mod move mut pub ref return self Self static str struct super trait true type u8 u16 u32 u64 u128 union unsafe use usize where while") });
            add(".swift", new Syntax { comments = slashes, blocks = new[] { Star, Quotes3 }, quotes = "\"",
                words = Words(Common + "actor as associatedtype async await defer deinit extension fallthrough fileprivate func guard in indirect init inout internal is lazy let mutating nil open operator override protocol repeat rethrows self Self some struct subscript throws typealias unowned var weak where") });
            add(".php", new Syntax { comments = new[] { "//", "#" }, blocks = new[] { Star },
                words = Words(Common + "abstract and array as bool callable clone declare echo elseif empty endfor endforeach endif endswitch endwhile extends final float fn foreach function global goto implements include include_once instanceof int isset iterable list match mixed namespace object or print readonly require require_once string trait unset use var void xor yield", true) });
            add(".proto", new Syntax { comments = slashes, blocks = new[] { Star },
                words = Words("bool bytes double enum extend extensions false fixed32 fixed64 float import int32 int64 map message oneof option optional package repeated required reserved returns rpc service sfixed32 sfixed64 sint32 sint64 stream string syntax true uint32 uint64") });
            add(".json .jsonc .json5 .webmanifest", new Syntax { comments = slashes, blocks = new[] { Star }, words = Words("false null true") });
            add(".css", new Syntax { blocks = new[] { Star }, words = Words(""), lead = new Regex(@"^\s*(@[\w-]+|[\w-]+(?=\s*:\s))") });
            add(".scss .less", new Syntax { comments = slashes, blocks = new[] { Star }, words = Words(""), lead = new Regex(@"^\s*(@[\w-]+|[$\w-]+(?=\s*:\s))") });
            add(".py .pyw .pyi", new Syntax { comments = hash, blocks = new[] { Quotes3, Single3 },
                words = Words("and as assert async await break class continue def del elif else except False finally for from global if import in is lambda match None nonlocal not or pass raise return self True try while with yield") });
            add(".rb .rake gemfile rakefile", new Syntax { comments = hash, loose = true,
                words = Words("alias and begin break case class def defined? do else elsif end ensure false for if in module next nil not or redo require rescue retry return self super then true undef unless until when while yield") });
            add(".sh .bash .zsh .bashrc .profile", new Syntax { comments = hash, loose = true,
                words = Words("break case continue declare do done elif else esac eval exec exit export false fi for function if in local readonly return select set shift source then trap true unset until while") });
            add(".ps1 .psm1 .psd1", new Syntax { comments = hash, loose = true, escape = '`', blocks = new[] { new Block { Open = "<#", Close = "#>" } },
                words = Words("begin break catch class continue data do dynamicparam else elseif end enum exit filter finally for foreach function if in param process return switch throw trap try until using while", true) });
            add(".bat .cmd", new Syntax { comments = new[] { "rem ", "::" }, loose = true, quotes = "\"", escape = '\0',
                words = Words("call defined do echo else endlocal equ errorlevel exist exit for geq goto gtr if in leq lss neq not off on pause popd pushd set setlocal shift", true) });
            add(".sql", new Syntax { comments = new[] { "--" }, blocks = new[] { Star }, escape = '\0',
                words = Words("add all alter and as asc begin between by case cast check column commit constraint create cross database declare default delete desc distinct drop else end exec exists foreign from full function grant group having if in index inner insert int integer into is join key left like limit not null offset on or order outer primary procedure references replace returns right rollback select set table text then top transaction trigger truncate union unique update values varchar view when where while with", true) });
            add(".lua", new Syntax { comments = new[] { "--" }, blocks = new[] { new Block { Open = "--[[", Close = "]]" }, new Block { Open = "[[", Close = "]]", Ink = Ink.Text } },
                words = Words("and break do else elseif end false for function goto if in local nil not or repeat return then true until while") });
            add(".vb .vbs .bas", new Syntax { comments = new[] { "'" }, quotes = "\"", escape = '\0',
                words = Words("addhandler and andalso as boolean byref byval call case catch class const dim do each else elseif end enum exit false finally for friend function get handles if implements imports in inherits integer is loop me module mybase namespace new next not nothing of option or orelse overrides private property protected public readonly return select set shared string structure sub then throw to true try until using when while with", true) });
            add(".pl .pm .r .tcl", new Syntax { comments = hash, loose = true,
                words = Words("else elsif FALSE for foreach function if in last local my next NULL our package proc repeat require return set sub TRUE unless until use while") });
            add(".yml .yaml", new Syntax { comments = hash, loose = true, words = Words("false no null off on true yes"), lead = new Regex(@"^\s*(- +)*[^\s#'""][^:#]*(?=:(\s|$))") });
            add(".toml .ini .cfg .conf .properties .editorconfig .gitconfig .gitmodules .env .service", new Syntax { comments = new[] { "#", ";" }, loose = true,
                words = Words("false no off on true yes", true), lead = new Regex(@"^\s*(\[.*\]|[^\s=#;\[][^=#;]*?(?=\s*=))") });
            add(".mk makefile .cmake cmakelists.txt kconfig", new Syntax { comments = hash, loose = true,
                words = Words("bool config default define depends else elseif endfunction endif endmacro foreach endforeach function help if ifdef ifeq ifndef ifneq include macro menu endmenu on off select set string tristate"),
                lead = new Regex(@"^[\w./%$()-]+(?=\s*:(?!=))") });
            add("dockerfile .dockerfile", new Syntax { comments = hash, loose = true, words = Words("AS"),
                lead = new Regex(@"^\s*(ADD|ARG|CMD|COPY|ENTRYPOINT|ENV|EXPOSE|FROM|HEALTHCHECK|LABEL|ONBUILD|RUN|SHELL|STOPSIGNAL|USER|VOLUME|WORKDIR)\b", RegexOptions.IgnoreCase) });
            add(".md .markdown", new Syntax { blocks = new[] { new Block { Open = "```", Close = "```", Ink = Ink.Text } }, quotes = "`", escape = '\0', lead = new Regex(@"^#{1,6} .*") });
            add(".xml .xaml .axaml .html .htm .xhtml .vue .svelte .svg .csproj .vbproj .fsproj .vcxproj .props .targets .config .resx .manifest .nuspec .plist .xsd .xsl .xslt .wsdl",
                new Syntax { markup = true, blocks = new[] { new Block { Open = "<!--", Close = "-->" } } });
            return d;
        }

        /// <summary>Returns null for files without colors.</summary>
        public static Syntax Of(string path)
        {
            string name = path.Substring(path.LastIndexOf('/') + 1);
            Syntax s;
            return ByName.TryGetValue(name, out s) || (name.LastIndexOf('.') >= 0 && ByName.TryGetValue(name.Substring(name.LastIndexOf('.')), out s)) ? s : null;
        }

        /// <summary>Whether the color of a line can depend on the lines before it.</summary>
        public bool SpansLines { get { return blocks.Length > 0 || markup; } }

        // ---------- Files ----------

        /// <summary>Colors the lines of a diff.</summary>
        /// <param name="whole">
        /// The same diff with every line of the file, or null. It tells whether a hunk starts inside a comment that was opened above it.
        /// </param>
        public void Color(List<DiffLine> lines, List<DiffLine> whole)
        {
            Dictionary<string, int> olds = new Dictionary<string, int>(), news = new Dictionary<string, int>();
            if (whole != null) Walk(whole, olds, news, true);
            Walk(lines, olds, news, false);
        }

        // The old and the new version are read side by side, because a changed line can open or close a comment in only one of them.
        void Walk(List<DiffLine> lines, Dictionary<string, int> olds, Dictionary<string, int> news, bool learn)
        {
            int a = 0, b = 0;              // states of the old and the new version
            bool newA = false, newB = false;   // a hunk has started
            foreach (DiffLine l in lines)
            {
                if (l.Kind == '@') { newA = newB = !learn; if (!learn) a = b = 0; continue; }
                if ((l.Kind != ' ' && !l.IsChange) || l.Text.Length == 0) continue;
                if (learn) { if (l.OldNo != null) olds[l.OldNo] = a; if (l.NewNo != null) news[l.NewNo] = b; }
                if (newA && l.OldNo != null) { olds.TryGetValue(l.OldNo, out a); newA = false; }
                if (newB && l.NewNo != null) { news.TryGetValue(l.NewNo, out b); newB = false; }
                string text = l.Text.Substring(1);
                List<Token> to = learn ? null : new List<Token>();
                if (l.Kind == '-') a = Line(text, a, to);
                else if (l.Kind == '+') b = Line(text, b, to);
                else
                {
                    int before = b;
                    b = Line(text, b, to);
                    a = a == before ? b : Line(text, a, null);
                }
                l.Tokens = to;
            }
        }

        public void Color(IEnumerable<BlameLine> file)
        {
            int state = 0;
            foreach (BlameLine l in file) state = Line(l.Text, state, l.Tokens = new List<Token>());
        }

        // ---------- One line ----------

        static void Add(List<Token> to, int start, int end, Ink ink)
        {
            if (to != null && end > start) to.Add(new Token { Start = start, Length = end - start, Ink = ink });
        }

        static bool At(string s, int i, string what) { return string.Compare(s, i, what, 0, what.Length, StringComparison.OrdinalIgnoreCase) == 0; }

        static bool IsWord(char c) { return char.IsLetterOrDigit(c) || c == '_'; }

        /// <summary>Colors a line and returns the state the next one starts with.</summary>
        int Line(string s, int state, List<Token> to)
        {
            if (s.Length > MaxLength) return state;
            int i = 0;
            if (state > 0 && !Finish(s, 0, 0, state, to, ref i)) return state;
            if (state == 0 && lead != null)
            {
                Match m = lead.Match(s);
                if (m.Success) { i = m.Length; Add(to, m.Value.Length - m.Value.TrimStart().Length, i, Ink.Keyword); }
            }
            bool tag = state == InTag;
            while (i < s.Length)
            {
                char c = s[i], prev = i == 0 ? ' ' : s[i - 1];
                int block = tag ? -1 : BlockAt(s, i);
                if (block >= 0)
                {
                    if (!Finish(s, i, i + blocks[block].Open.Length, block + 1, to, ref i)) return block + 1;
                    continue;
                }
                if (!markup && IsComment(s, i, prev)) { Add(to, i, s.Length, Ink.Comment); break; }
                if (markup && !tag)
                {
                    if (c == '<' && i + 1 < s.Length && (char.IsLetter(s[i + 1]) || "/!?".IndexOf(s[i + 1]) >= 0))
                    {
                        int from = i;
                        for (i += 2; i < s.Length && (IsWord(s[i]) || "-.:".IndexOf(s[i]) >= 0); ) i++;
                        Add(to, from, i, Ink.Keyword);
                        tag = true;
                    }
                    else i++;
                    continue;
                }
                if (tag && (c == '>' || ((c == '/' || c == '?') && At(s, i + 1, ">"))))
                {
                    int from = i;
                    i += c == '>' ? 1 : 2;
                    Add(to, from, i, Ink.Keyword);
                    tag = false;
                    continue;
                }
                if (quotes.IndexOf(c) >= 0 && !(loose && IsWord(prev)))
                {
                    int end = EndOfQuote(s, i);
                    if (end > 0) { Add(to, i, end, Ink.Text); i = end; continue; }   // otherwise it is an apostrophe
                }
                if (!tag && IsWord(c))
                {
                    int from = i;
                    bool number = c >= '0' && c <= '9';
                    while (i < s.Length && (IsWord(s[i]) || (number && s[i] == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])))) i++;
                    if (words == null) continue;
                    if (number) Add(to, from, i, Ink.Number);
                    else if (".$@".IndexOf(prev) < 0 && words.Contains(s.Substring(from, i - from))) Add(to, from, i, Ink.Keyword);
                    continue;
                }
                i++;
            }
            return tag ? InTag : 0;
        }

        /// <summary>Colors a block up to its end. Returns false if it goes on in the next line.</summary>
        bool Finish(string s, int start, int from, int state, List<Token> to, ref int i)
        {
            Block b = blocks[state - 1];
            int end = s.IndexOf(b.Close, from, StringComparison.Ordinal);
            i = end < 0 ? s.Length : end + b.Close.Length;
            Add(to, start, i, b.Ink);
            return end >= 0;
        }

        bool IsComment(string s, int i, char prev)
        {
            if (loose ? !char.IsWhiteSpace(prev) : prev == ':' || prev == '\\') return false;   // not in http:// or \//
            foreach (string c in comments) if (At(s, i, c)) return true;
            return false;
        }

        int BlockAt(string s, int i)
        {
            for (int n = 0; n < blocks.Length; n++) if (At(s, i, blocks[n].Open)) return n;
            return -1;
        }

        /// <summary>Returns the position after the closing quote, or -1 if there is none on this line.</summary>
        int EndOfQuote(string s, int start)
        {
            for (int i = start + 1; i < s.Length; i++)
            {
                if (s[i] == escape && !markup) i++;
                else if (s[i] == s[start]) return i + 1;
            }
            return -1;
        }
    }
}
