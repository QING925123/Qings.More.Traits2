"""隔离执行消息入口及 showOnce 逻辑，模拟队列出队时的角色状态。"""
from pathlib import Path
import sys
import subprocess
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from source_paths import read_source

source = read_source("MessageSystem_*.cs")
send = source[source.index("public bool CheckAndShowMessage"):source.index("/// <summary>保存游戏数据")]
entries = source[source.index("public static void CheckTraitMessages"):source.index("/// <summary>\n    /// 角色编辑器兼容性补丁")]
code = """
using System;
using System.Collections.Generic;
using System.Linq;
static class Strings {
    public static bool NullOrEmpty(this string s) => string.IsNullOrEmpty(s);
    public static string Translate(this string s, object a, object b) => s;
}
class Probe {
    class TraitMessageExtension {
        public string messageText = "text", messageKey = "key";
        public bool showOnce = true;
    }
    class Def {
        public string defName = "A";
        public TraitMessageExtension ext = new();
        public T GetModExtension<T>() where T:class => ext as T;
    }
    class Trait(Def d) { public Def def = d; public bool Suppressed; }
    class Set { public List<Trait> allTraits = new(); }
    class Story { public Set traits = new(); }
    class Pawn {
        public bool Dead, Destroyed;
        public Story story = new();
        public object Map = Find.CurrentMap, Faction = new();
        public object Named(string key) => this;
        public string GetUniqueLoadID() => "pawn";
    }
    static class Find { public static object CurrentMap = new(); }
    static class Qing_Mod { public static class Settings { public static bool ShowTraitNotifications = true; } }
    static class MessageTypeDefOf { public static object NeutralEvent = new(); }
    static class Messages {
        public static List<Pawn> sent = new();
        public static void Message(string text, Pawn pawn, object type) => sent.Add(pawn);
    }
    class Game {
        public List<object> components = new();
        public T GetComponent<T>() where T:class => components.OfType<T>().FirstOrDefault();
    }
    static class Current { public static Game Game = new(); }
    class Qing_MessageSystem {
        public Qing_MessageSystem(Game game) {}
        HashSet<string> shownMessagePawns = new();
""" + send + """
    }
    static class Qing_MessagePatcher {
""" + entries + """
    static void Main() {
        int checks = 0, failures = 0;
        Pawn p = new();
        Def d = new();
        Trait old = new(d), fresh = new(d);
        var list = p.story.traits.allTraits;
        void Check(string name, int expected) {
            checks++;
            if (Messages.sent.Count != expected || Messages.sent.Any(target => target != p)) {
                failures++;
                Console.WriteLine($"{name}: expected {expected}, got {Messages.sent.Count}");
            }
            Messages.sent.Clear();
        }
        void Add(Trait t) => Qing_MessagePatcher.OnTraitAdded(p,t);
        list.Add(old);
        list.Remove(old);
        list.Add(new Trait(new Def { defName = "B" }));
        Add(old); Check("removed before dispatch",0);
        list.Add(fresh);
        Add(fresh); Check("first valid gain",1);
        Qing_MessagePatcher.CheckTraitMessages(p); Check("spawn dedup",0);
        Current.Game = new();
        list.Clear();
        list.Add(fresh);
        Add(old); Check("same def after Clear, second event deduplicated",1);
        Add(fresh); Check("same def once",0);
        d.ext.showOnce = false;
        Add(old); Check("stale repeatable event",0);
        fresh.Suppressed = true;
        Add(fresh); Check("suppressed",0);
        Qing_MessagePatcher.CheckTraitMessages(p); Check("suppressed scan",0);
        fresh.Suppressed = false;
        p.Dead = true;
        Add(fresh); Check("dead",0);
        p.Dead = false;
        p.Destroyed = true;
        Add(fresh); Check("destroyed",0);
        Qing_MessagePatcher.CheckTraitMessages(p); Check("destroyed scan",0);
        p.Destroyed = false;
        p.Map = new();
        Add(fresh); Check("other map",0);
        p.Map = Find.CurrentMap;
        Add(fresh); Add(fresh); Check("repeatable",2);
        p.story = null;
        Add(fresh); Check("missing story",0);
        Console.WriteLine($"{checks} checks, {failures} failures");
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }
}
"""
with tempfile.TemporaryDirectory(prefix="QingMessageProbe") as temp:
    work = Path(temp)
    (work / "Probe.cs").write_text(code, encoding="utf-8")
    (work / "Probe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
        '<TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>'
        '<NuGetAudit>false</NuGetAudit></PropertyGroup></Project>', encoding="utf-8")
    subprocess.run(["dotnet", "run", "-c", "Release"], cwd=work, check=True)
