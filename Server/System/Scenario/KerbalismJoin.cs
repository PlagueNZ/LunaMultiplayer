using LunaConfigNode.CfgNode;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Server.System.Scenario
{
    /// <summary>
    /// PiMP (Jacob, 28 Dec 2026): Kerbalism with more than one game online. Kerbalism keeps everything in one scenario, science
    /// data on board included, and every game simulates every craft, so the last game to send its copy overwrote what the others
    /// knew. Here one game answers for each craft: the one with its Update lock, else its UnloadedUpdate lock. At the Space Center
    /// a game holds no locks; then the game that answered last goes on, as long as it is online.
    /// Findings: PiMP repo, Documents/plans/2026-12-28_Kerbalism_with_two_games.md.
    ///
    /// Not thread safe: called under the scenario's lock (ScenarioDataUpdater).
    /// </summary>
    public class KerbalismJoin
    {
        public const string Module = "Kerbalism";
        private const string Craft = "vessels2", Crew = "kerbals", Storms = "bodies", Firsts = "landmarks", Science = "subjectData", Scans = "scan_global";

        /// <summary>When a craft changes hands, how long the last game's final copy is still waited for.</summary>
        public static readonly TimeSpan HandOver = TimeSpan.FromSeconds(8);

        private class Answer { public string Player; public DateTime? AskedAt; }

        private readonly Dictionary<string, Answer> _craft = new Dictionary<string, Answer>();
        private readonly Dictionary<string, string> _crew = new Dictionary<string, string>();
        private string _storms;

        // The server's state, given from outside for the tests.
        public Func<string, string> LockOwner = _ => null;
        public Func<string, bool> Online = _ => true;
        public Func<string, bool> CraftExists = _ => true;
        /// <summary>Kerbal name to the id of the craft they are aboard.</summary>
        public Func<Dictionary<string, string>> CrewAboard = () => new Dictionary<string, string>();

        /// <summary>
        /// Changes <paramref name="incoming"/>, a game's whole scenario, to what the server should store. Returns the part
        /// that is news to the other games, as config node text without a root.
        /// </summary>
        public string Join(ConfigNode existing, ConfigNode incoming, string sender, DateTime now)
        {
            var news = new StringBuilder();
            JoinCraft(existing, incoming, sender, now, news);
            JoinCrew(existing, incoming, sender, now, news);
            JoinStorms(existing, incoming, sender, news);
            JoinFirsts(existing, incoming);
            JoinScience(existing, incoming);
            JoinScans(existing, incoming);
            // Not told: science progress (LMP shares the subjects themselves) and scans (a game gets them when it joins).
            if (Child(incoming, Firsts) is ConfigNode firsts) news.Append(firsts).Append('\n');
            return news.ToString();
        }

        /// <summary>Which game answers for which craft, as config node text; a game at the Space Center has no locks to go by.</summary>
        public string Answers()
        {
            var text = new StringBuilder("answers\n{\n");
            foreach (var craft in _craft) text.Append(craft.Key).Append(" = ").Append(craft.Value.Player).Append('\n');
            return text.Append("}\n").ToString();
        }

        /// <summary>The game that answers for this craft now. <paramref name="sender"/> takes it when nobody does.</summary>
        internal string AnswersFor(string craftId, string sender, DateTime now)
        {
            var owner = LockOwner(craftId);
            if (owner != null && !Online(owner)) owner = null;
            if (!_craft.TryGetValue(craftId, out var answer))
            {
                _craft[craftId] = answer = new Answer { Player = owner ?? sender };
                return answer.Player;
            }

            var lastIsOnline = answer.Player == sender || Online(answer.Player);
            var wanted = owner ?? (lastIsOnline ? answer.Player : sender);
            if (wanted == answer.Player)
            {
                answer.AskedAt = null;
                return wanted;
            }
            // The last game sends its final copy as it gives the craft up; the new one's copy is older until it has had that.
            if (lastIsOnline)
            {
                if (answer.AskedAt == null) answer.AskedAt = now;
                if (now - answer.AskedAt.Value < HandOver) return answer.Player;
            }
            answer.Player = wanted;
            answer.AskedAt = null;
            return wanted;
        }

        /// <summary>
        /// Whether this game's supplies for the craft count. Only looks: who answers changes with the scenario, not here.
        /// With no lock and nobody named, or the named game gone, anybody's do.
        /// </summary>
        public bool MaySendSupplies(string craftId, string sender)
        {
            var owner = LockOwner(craftId);
            if (owner != null && Online(owner)) return owner == sender;
            return !_craft.TryGetValue(craftId, out var answer) || answer.Player == sender || !Online(answer.Player);
        }

        private void JoinCraft(ConfigNode existing, ConfigNode incoming, string sender, DateTime now, StringBuilder news)
        {
            var have = ByName(Child(existing, Craft));
            var sent = ByName(Child(incoming, Craft));
            var joined = new List<ConfigNode>();
            var fresh = new StringBuilder();
            foreach (var craft in sent)
            {
                if (AnswersFor(craft.Key, sender, now) == sender)
                {
                    joined.Add(craft.Value);
                    fresh.Append(craft.Value).Append('\n');
                }
                else joined.Add(have.TryGetValue(craft.Key, out var kept) ? kept : craft.Value);
            }
            // A game writes only the craft it has; one it has not received yet is not gone.
            foreach (var craft in have)
                if (!sent.ContainsKey(craft.Key) && CraftExists(craft.Key)) joined.Add(craft.Value);
            foreach (var gone in _craft.Keys.Where(id => !sent.ContainsKey(id) && !CraftExists(id)).ToList()) _craft.Remove(gone);

            Replace(incoming, Craft, joined);
            if (fresh.Length > 0) news.Append(Craft).Append("\n{\n").Append(fresh).Append("}\n");
        }

        private void JoinCrew(ConfigNode existing, ConfigNode incoming, string sender, DateTime now, StringBuilder news)
        {
            var have = ByName(Child(existing, Crew));
            var sent = ByName(Child(incoming, Crew));
            var aboard = CrewAboard();
            var joined = new List<ConfigNode>();
            var fresh = new StringBuilder();
            foreach (var key in sent.Keys.Union(have.Keys).ToList())
            {
                // Aboard: with the craft. At home: the game that had them last knows about the recovery.
                var name = key.Replace("___", " ");
                string answers;
                if (aboard.TryGetValue(name, out var craft)) _crew[name] = answers = AnswersFor(craft, sender, now);
                else if (!_crew.TryGetValue(name, out answers) || (answers != sender && !Online(answers))) answers = sender;

                sent.TryGetValue(key, out var theirs);
                if (answers == sender)
                {
                    if (theirs == null) continue;   // dead, and forgotten by the game that answers for them
                    joined.Add(theirs);
                    fresh.Append(theirs).Append('\n');
                }
                else joined.Add(have.TryGetValue(key, out var kept) ? kept : theirs);
            }
            Replace(incoming, Crew, joined);
            if (fresh.Length > 0) news.Append(Crew).Append("\n{\n").Append(fresh).Append("}\n");
        }

        /// <summary>Storms come from chance, so from one game: the first to send, while it is online.</summary>
        private void JoinStorms(ConfigNode existing, ConfigNode incoming, string sender, StringBuilder news)
        {
            if (_storms == null || (_storms != sender && !Online(_storms))) _storms = sender;
            if (_storms == sender)
            {
                if (Child(incoming, Storms) is ConfigNode storms) news.Append(storms).Append('\n');
            }
            else if (Child(existing, Storms) is ConfigNode kept) Replace(incoming, Storms, kept.GetAllNodes());
        }

        private static void JoinFirsts(ConfigNode existing, ConfigNode incoming)
        {
            var have = Child(existing, Firsts);
            var sent = Child(incoming, Firsts);
            if (have == null || sent == null) return;
            foreach (var first in have.GetAllValues().Where(v => IsTrue(v.Value)))
                if (!IsTrue(Text(sent, first.Key))) Set(sent, first.Key, first.Value);
        }

        private static void JoinScience(ConfigNode existing, ConfigNode incoming)
        {
            var sent = ByName(Child(incoming, Science));
            foreach (var subject in ByName(Child(existing, Science)))
                if (!sent.TryGetValue(subject.Key, out var theirs) || Number(theirs, "percentRetrieved") < Number(subject.Value, "percentRetrieved"))
                    sent[subject.Key] = subject.Value;
            Replace(incoming, Science, sent.Values);
        }

        private static void JoinScans(ConfigNode existing, ConfigNode incoming)
        {
            string Key(ConfigNode n) => Text(n, "bodyIndex") + "|" + Text(n, "experimentType") + "|" + Text(n, "sensorType");
            var have = Child(existing, Scans);
            if (have == null) return;
            var joined = new Dictionary<string, ConfigNode>();
            foreach (var entry in Child(incoming, Scans)?.GetAllNodes() ?? new List<ConfigNode>()) joined[Key(entry)] = entry;
            foreach (var entry in have.GetAllNodes())
                if (!joined.TryGetValue(Key(entry), out var theirs) || Number(theirs, "observed") < Number(entry, "observed"))
                    joined[Key(entry)] = entry;
            Replace(incoming, Scans, joined.Values);
        }

        #region Config nodes

        // GetNode throws when a name is listed twice; GetNodes does not.
        private static ConfigNode Child(ConfigNode node, string name) => node?.GetNodes(name).Select(n => n.Value).FirstOrDefault();

        private static Dictionary<string, ConfigNode> ByName(ConfigNode parent)
        {
            var nodes = new Dictionary<string, ConfigNode>();
            if (parent != null) foreach (var node in parent.GetAllNodes()) nodes[node.Name] = node;
            return nodes;
        }

        private static void Replace(ConfigNode scenario, string name, IEnumerable<ConfigNode> children)
        {
            var parent = Child(scenario, name);
            var list = children.ToList();
            if (parent == null)
            {
                if (list.Count == 0) return;
                scenario.AddNode(parent = new ConfigNode(name, scenario));
            }
            parent.Nodes.Clear();
            foreach (var child in list) parent.AddNode(child);
        }

        private static string Text(ConfigNode node, string key) => node.GetValues(key).Select(v => v.Value).FirstOrDefault();

        private static bool IsTrue(string text) => bool.TryParse(text, out var value) && value;

        private static double Number(ConfigNode node, string key) =>
            double.TryParse(Text(node, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;

        private static void Set(ConfigNode node, string key, string value)
        {
            if (node.GetValues(key).Any()) node.UpdateValue(key, value);
            else node.CreateValue(new CfgNodeValue<string, string>(key, value));
        }

        #endregion
    }
}
