using System;
using System.Collections.Generic;
namespace UnityEngine { }
namespace BepInEx.Bootstrap { }
namespace HarmonyLib { public class HarmonyPatch : Attribute { public HarmonyPatch(Type t, string method) {} } }
public enum GlobalKeys { NoPseudoDrops }
public class ZoneSystem { public static ZoneSystem instance = new(); public bool Disabled; public bool GetGlobalKey(GlobalKeys key) => Disabled; }
public static class HashExtensions
{
    public static int GetStableHashCode(this string str)
    {
        unchecked { int a = 5381, b = a; for (int i = 0; i < str.Length; i += 2) { a = ((a << 5) + a) ^ str[i]; if (i == str.Length - 1) break; b = ((b << 5) + b) ^ str[i + 1]; } return a + b * 1566083941; }
    }
}
public class Prefab { public string name; }
public class Drop { public Prefab m_prefab; public float m_chance; public bool m_levelMultiplier; }
public class CharacterDrop { public static Dictionary<int,int> s_pseudoCounter = new(); public List<Drop> m_drops = new(); public void GenerateDropList() {} }
public class Stats { public Dictionary<string,float>[] m_enemyStats = { new() }; }
public class Profile { public Stats[] m_playerStats = { new() }; }
public class Game { public static Game instance = new(); public Profile Profile = new(); public Profile GetPlayerProfile() => Profile; public void RPC_RegisterKill() {} }
public class Player : Character { public static Player m_localPlayer; public Dictionary<string,string> m_customData = new(); public string GetPlayerName() => "TestPlayer"; public void Load() {} }
public class HitData { public Character Attacker; public Character GetAttacker() => Attacker; }
public class Character { public string m_name = "$enemy_cultist"; public int Level = 1; public int GetLevel() => Level; public bool IsPlayer() => this is Player; public void OnDeath() {} }
public class ZNetView { public bool Owner = true; public ZDO Data = new(); public bool IsOwner() => Owner; public ZDO GetZDO() => Data; public static implicit operator bool(ZNetView v) => v != null; public static bool operator !(ZNetView v) => v == null; }
public class ZDO { readonly Dictionary<string,bool> values = new(); public bool GetBool(string key) => values.TryGetValue(key,out var value) && value; public void Set(string key,bool value) => values[key] = value; }
public static class ZDOVars { public static int s_attackers = 123; }
