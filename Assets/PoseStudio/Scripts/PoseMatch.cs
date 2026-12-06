using System;
using System.Collections.Generic;
using System.Text;

namespace PoseStudio
{
    // Fuzzy name matching for bones and blendshapes that an item names but the model does not
    // have. Names are cut into words (camelCase, digits, any separator), a side (left/right) is
    // taken out, common words are brought to one spelling (blink = close, eyebrow = brow,
    // sorrow = sad...) and rig or exporter prefixes are dropped. Two names then score by the
    // words they share, with a little weight on plain spelling to break ties. A left name never
    // matches a right one.
    public static class NameMatch
    {
        public sealed class Parsed
        {
            public string raw;
            public List<string> words = new List<string>();   // canonical words, in order
            public HashSet<string> set = new HashSet<string>();
            public char side;                                  // 'L', 'R' or '\0'
            public string flat = "";                           // words joined, for spelling
            public string plain = "";                          // the name as written, minus sides
        }

        // ---------------- word tables ----------------

        static Dictionary<string, string> Map(params string[] pairs)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                foreach (string w in pairs[i].Split(' ')) if (w.Length > 0) d[w] = pairs[i + 1];
            return d;
        }

        static HashSet<string> Set(string words)
        {
            return new HashSet<string>(words.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }

        // words that mean the same on a face
        static readonly Dictionary<string, string> SHAPE_SYN = Map(
            "eye eyes eyelid eyelids lid lids pupil pupils iris irises eyeball eyeballs", "eye",
            "blink blinks close closed closing shut wink", "close",
            "brow brows eyebrow eyebrows brw mayu", "brow",
            "mouth mth lip lips kuchi", "mouth",
            "teeth tooth ha", "teeth",
            "fang fangs fung", "fang",
            "happy joy smile smiling fun laugh laughing grin", "happy",
            "angry anger mad ikari", "angry",
            "sad sorrow sadness cry crying", "sad",
            "surprised surprise shock shocked odoroki", "surprised",
            "relaxed relax calm", "relaxed",
            "neutral default normal natural", "neutral",
            "up raise raised raising upper", "up",
            "down lower lowered drop", "down",
            "open opened", "open",
            "wide widen spread", "wide",
            "squint narrow", "squint",
            "pucker whistle kiss pout duck", "pucker",
            "tongue tng bero", "tongue",
            "cheek cheeks hoho", "cheek",
            "jaw chin", "jaw",
            "look gaze", "look",
            "a aa", "aa", "i ih", "ih", "u ou oo", "ou", "e ee", "ee", "o oh", "oh");

        static readonly HashSet<string> SHAPE_NOISE = Set(
            "fcl all face head body bs blendshape blendshapes shape shapes key keys morph morphs exp " +
            "expression expressions vrc v phon phoneme phonemes viseme visemes mmd the side vrm clip blend");

        static readonly HashSet<string> VOWELS = Set("aa ih ou ee oh");

        // bone words
        static readonly Dictionary<string, string> BONE_SYN = Map(
            "clavicle collar collarbone shoulder", "shoulder",
            "forearm elbow", "forearm",
            "calf knee shin", "shin",
            "thigh", "thigh",
            "wrist hand", "hand",
            "ankle foot", "foot",
            "toe toes toebase", "toe",
            "pelvis hips hip", "hips",
            "jaw chin", "jaw",
            "eye eyes eyeball", "eye",
            "brow brows eyebrow eyebrows", "brow",
            "breast breasts boob boobs bust oppai", "breast",
            "butt buttock buttocks glute glutes", "butt",
            "tail tails shippo", "tail",
            "hair hairs kami", "hair",
            "ear ears mimi", "ear",
            "head atama", "head");

        static readonly HashSet<string> BONE_NOISE = Set(
            "valvebiped valve biped bip mixamorig armature def org mch j jnt joint bone bones cc base skeleton rig b sec");

        // whole names in Japanese (MMD morphs and bones)
        static readonly Dictionary<string, string> JP = Map(
            "まばたき", "eye close", "ウィンク", "eye close", "ウインク", "eye close",
            "笑い", "eye happy", "にこり", "happy", "怒り", "angry", "困る", "sad", "びっくり", "surprised",
            "あ", "aa", "い", "ih", "う", "ou", "え", "ee", "お", "oh",
            "上", "up", "下", "down", "眉", "brow", "目", "eye", "口", "mouth", "舌", "tongue");

        // ---------------- parsing ----------------

        public static Parsed Parse(string name, bool bone)
        {
            Parsed p = new Parsed();
            p.raw = name ?? "";
            string s = p.raw.Trim();
            int cut = Math.Max(s.LastIndexOf(':'), s.LastIndexOf('|'));
            if (cut >= 0 && cut < s.Length - 1) s = s.Substring(cut + 1);

            // Japanese side marks and whole-name words
            if (s.IndexOf('左') >= 0) p.side = 'L';
            else if (s.IndexOf('右') >= 0) p.side = 'R';
            string jpKey = s.Replace("左", "").Replace("右", "").Trim();
            string jp;
            List<string> raw = new List<string>();
            if (JP.TryGetValue(jpKey, out jp)) raw.AddRange(jp.Split(' '));
            else raw.AddRange(Words(s));

            Dictionary<string, string> syn = bone ? BONE_SYN : SHAPE_SYN;
            HashSet<string> noise = bone ? BONE_NOISE : SHAPE_NOISE;
            bool dropNumber = false;
            for (int i = 0; i < raw.Count; i++)
            {
                string w = raw[i];
                if (w.Length == 0) continue;
                bool num = char.IsDigit(w[0]);
                if (num && dropNumber) { dropNumber = false; continue; }   // the 01 of Bip01
                dropNumber = false;
                if (w == "l" || w == "left" || w == "lft") { if (p.side == '\0') p.side = 'L'; continue; }
                if (w == "r" || w == "right" || w == "rgt") { if (p.side == '\0') p.side = 'R'; continue; }
                if (noise.Contains(w)) { dropNumber = w == "bip" || w == "blend" || w == "shape"; continue; }
                if (w.StartsWith("blendshape")) continue;
                string c;
                if (syn.TryGetValue(w, out c)) w = c;
                else if (!num && w.Length == 1) continue;                 // stray letters
                if (num) w = w.TrimStart('0').Length == 0 ? "0" : w.TrimStart('0');
                p.words.Add(w);
            }
            if (bone) Compound(p.words);
            else
                for (int i = p.words.Count - 2; i >= 0; i--)
                    if (p.words[i] == "eye" && p.words[i + 1] == "brow") p.words.RemoveAt(i);   // EyeBrow
            for (int i = 0; i < p.words.Count; i++) p.set.Add(p.words[i]);
            if (!bone)
                foreach (string v in VOWELS) if (p.set.Contains(v)) { p.set.Add("mouth"); break; }
            StringBuilder sb = new StringBuilder();
            foreach (string w in p.words) sb.Append(w);
            p.flat = sb.ToString();
            StringBuilder pl = new StringBuilder();
            foreach (string w in Words(s))
                if (w != "l" && w != "r" && w != "left" && w != "right" && w != "lft" && w != "rgt") pl.Append(w);
            p.plain = pl.ToString();
            return p;
        }

        // "upper arm" and "upperarm" are one bone, and so on
        static void Compound(List<string> w)
        {
            for (int i = 0; i < w.Count; i++)
            {
                string a = w[i], b = i + 1 < w.Count ? w[i + 1] : null;
                string one = null;
                if (b != null)
                {
                    if (a == "upper" && b == "arm") one = "upperarm";
                    else if (a == "lower" && b == "arm") one = "forearm";
                    else if (a == "fore" && b == "arm") one = "forearm";
                    else if (a == "upper" && b == "leg") one = "thigh";
                    else if (a == "lower" && b == "leg") one = "shin";
                    else if (a == "up" && b == "leg") one = "thigh";
                    else if (a == "upper" && b == "chest") one = "upperchest";
                }
                if (one != null) { w[i] = one; w.RemoveAt(i + 1); continue; }
                if (a == "upperarm" || a == "uparm") w[i] = "upperarm";
                else if (a == "lowerarm") w[i] = "forearm";
                else if (a == "upperleg" || a == "upleg") w[i] = "thigh";
                else if (a == "lowerleg") w[i] = "shin";
            }
        }

        // Cut a name into lower-case words at separators, case changes and digits.
        public static List<string> Words(string s)
        {
            List<string> outw = new List<string>();
            StringBuilder cur = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (!char.IsLetterOrDigit(ch)) { Flush(cur, outw); continue; }
                if (cur.Length > 0)
                {
                    char pv = s[i - 1];
                    bool split =
                        (char.IsLower(pv) && char.IsUpper(ch)) ||
                        (char.IsDigit(pv) != char.IsDigit(ch)) ||
                        (char.IsUpper(pv) && char.IsUpper(ch) && i + 1 < s.Length && char.IsLower(s[i + 1]));
                    if (split) Flush(cur, outw);
                }
                cur.Append(char.ToLowerInvariant(ch));
            }
            Flush(cur, outw);
            return outw;
        }

        static void Flush(StringBuilder cur, List<string> outw)
        {
            if (cur.Length > 0) { outw.Add(cur.ToString()); cur.Length = 0; }
        }

        // ---------------- scoring ----------------

        // 0 (nothing alike) to 1 (the same name).
        public static float Score(Parsed a, Parsed b)
        {
            if (a == null || b == null) return 0f;
            if (string.Equals(a.raw, b.raw, StringComparison.OrdinalIgnoreCase)) return 1f;
            if (a.side != '\0' && b.side != '\0' && a.side != b.side) return 0f;
            if (a.set.Count == 0 || b.set.Count == 0) return 0f;
            int inter = 0;
            foreach (string w in a.set) if (b.set.Contains(w)) inter++;
            if (inter == 0) return 0f;
            float dice = 2f * inter / (a.set.Count + b.set.Count);
            float spell = 1f - (float)Lev(a.flat, b.flat) / Math.Max(1, Math.Max(a.flat.Length, b.flat.Length));
            float s = 0.83f * dice + 0.15f * Math.Max(0f, spell);
            string ra = a.plain, rb = b.plain;
            s += 0.02f * (1f - (float)Lev(ra, rb) / Math.Max(1, Math.Max(ra.Length, rb.Length)));   // ties
            if (a.side != '\0' && b.side == '\0') s *= 0.8f;
            else if (a.side == '\0' && b.side != '\0') s *= 0.75f;
            if (s > 0.995f && a.side == b.side) s = 0.99f;   // only the very same name scores 1
            return s;
        }

        static string Plain(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        public static float Score(string a, string b, bool bone)
        {
            return Score(Parse(a, bone), Parse(b, bone));
        }

        static int Lev(string a, string b)
        {
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;
            int[] prev = new int[b.Length + 1], cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int c = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + c);
                }
                int[] t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }
    }
}
