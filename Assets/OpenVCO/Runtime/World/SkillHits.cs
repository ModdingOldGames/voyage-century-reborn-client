using System.Collections.Generic;
using UnityEngine;

namespace OpenVCO.World
{
    /// <summary>
    /// OpenVCO addition: the server sends a special skill's movement and its blows in the same moment, so the number stood
    /// over the target before the weapon had moved (skill4_1 strikes half way through its clip). The blow's number, flash and
    /// wound wait here for the strike the clip itself marks (its hit sounds and gunfire, ActorAnimator.StrikeTimes); several
    /// blows (Sword Dance) are spread over the clip's strikes. Only the picture waits: the damage has been done. A blow is
    /// shown at once when its target falls or goes, or when the movement is broken off.
    /// </summary>
    internal sealed class SkillHits
    {
        /// <summary>Blows that come this soon after the movement began belong to it (they are sent in the same server tick).</summary>
        const float Gather = 0.2f;

        /// <summary>How far a skill reaches at most (SkillReach on the server), with some room.</summary>
        const float Reach = 16f;

        /// <summary>The colour the server gives a skill's blow; an ordinary blow is yellow.</summary>
        static readonly Color32 SkillColour = new Color32(0xff, 0x80, 0x00, 0xff);

        sealed class Blow
        {
            public EntityView Victim; public Vector3 Head; public string Info; public Color Colour; public string Effect; public Vector3? From;
            public float At;
        }

        sealed class Move
        {
            public EntityView Actor; public string Clip; public float Begun; public float[] Strikes; public bool Open = true, Timed, Creature;
            public readonly List<Blow> Blows = new List<Blow>();
        }

        readonly List<Move> _moves = new List<Move>();

        /// <summary>An actor begins a skill's movement. One without a strike (a stance) holds nothing back. creature: the plain blow of
        /// a creature of our own, whose file says when it lands (ItemModels/OwnRig).</summary>
        public void Begin(EntityView actor, string clip, float[] strikes, bool creature = false)
        {
            for (int i = _moves.Count - 1; i >= 0; i--)
            {
                if (_moves[i].Actor != actor) continue;
                ShowAll(_moves[i]);
                _moves.RemoveAt(i);
            }
            if (strikes.Length > 0) _moves.Add(new Move { Actor = actor, Clip = clip, Begun = Time.time, Strikes = strikes, Creature = creature });
        }

        /// <summary>The actor swings again: what comes now is that swing's.</summary>
        public void Close(EntityView actor)
        {
            foreach (var move in _moves) if (move.Actor == actor) move.Open = false;
        }

        /// <summary>Keeps a blow back when it belongs to a skill under way, or to the blow of a creature of ours. Nothing else that
        /// strikes the player himself is kept back.</summary>
        public bool Hold(EntityView victim, string info, Color colour, string effect, Vector3? from)
        {
            if (_moves.Count == 0 || victim.Fallen) return false;
            if (HoldCreatures(victim, info, colour, effect, from)) return true;
            if (victim.IsSelf) return false;
            bool miss = info == "Miss";
            if (!miss && effect != "wound" && effect != "ward") return false;
            // a number is the player's own blow, a wound without one is somebody else's
            bool own = !string.IsNullOrEmpty(info);
            if (own && !miss && !SameColour(colour, SkillColour)) return false;
            foreach (var move in _moves)
            {
                if (move.Creature || !move.Open || Time.time - move.Begun > Gather || !move.Actor || move.Actor == victim || move.Actor.IsSelf != own) continue;
                if ((victim.transform.position - move.Actor.transform.position).sqrMagnitude > Reach * Reach) continue;
                move.Blows.Add(new Blow { Victim = victim, Head = HeadOf(victim), Info = info, Colour = colour, Effect = effect, From = from });
                return true;
            }
            return false;
        }

        /// <summary>The server sends a creature's blow right behind its swing, so it belongs to the swing that began last.</summary>
        bool HoldCreatures(EntityView victim, string info, Color colour, string effect, Vector3? from)
        {
            if (info != "Miss" && info != "Absorb" && effect != "wound" && effect != "ward") return false;
            if (!victim.IsSelf && victim.IsPrey) return false; // struck by a person, not by another creature
            for (int i = _moves.Count - 1; i >= 0; i--)
            {
                var move = _moves[i];
                if (!move.Creature || !move.Open || Time.time - move.Begun > Gather || !move.Actor || move.Actor == victim) continue;
                if ((victim.transform.position - move.Actor.transform.position).sqrMagnitude > Reach * Reach) continue;
                if (from is { } at && !Near(at, move.Actor.transform.position)) continue;
                move.Open = false; // one blow each
                move.Blows.Add(new Blow { Victim = victim, Head = HeadOf(victim), Info = info, Colour = colour, Effect = effect, From = from });
                return true;
            }
            return false;
        }

        static bool Near(Vector3 a, Vector3 b) => (a.x - b.x) * (a.x - b.x) + (a.z - b.z) * (a.z - b.z) < 4f;

        public void Tick(float now)
        {
            for (int i = _moves.Count - 1; i >= 0; i--)
            {
                var move = _moves[i];
                if (!move.Actor || !move.Actor.Performs(move.Clip))
                {
                    ShowAll(move);
                    _moves.RemoveAt(i);
                    continue;
                }
                float age = now - move.Begun;
                if (!move.Timed && (age >= Gather || age >= move.Strikes[0]))
                {
                    move.Timed = true;
                    move.Open = false;
                    float[] times = Times(move.Blows.Count, move.Strikes);
                    for (int b = 0; b < times.Length; b++) move.Blows[b].At = times[b];
                }
                for (int b = 0; b < move.Blows.Count; b++)
                {
                    var blow = move.Blows[b];
                    bool there = blow.Victim;
                    if (there) blow.Head = HeadOf(blow.Victim);
                    if (there && !blow.Victim.Fallen && (!move.Timed || age < blow.At)) continue;
                    move.Blows.RemoveAt(b--);
                    Show(blow);
                }
                if (move.Timed && move.Blows.Count == 0) _moves.RemoveAt(i);
            }
        }

        /// <summary>When each of so many blows is shown: one blow at the clip's last strike (the thrust that ends skill4_1), as many
        /// as there are strikes each at its own, any other number evenly from the first strike to the last.</summary>
        internal static float[] Times(int blows, float[] strikes)
        {
            var times = new float[blows];
            float first = strikes[0], last = strikes[strikes.Length - 1];
            for (int i = 0; i < blows; i++)
                times[i] = blows == 1 ? last : blows == strikes.Length ? strikes[i] : first + (last - first) * i / (blows - 1);
            return times;
        }

        static Vector3 HeadOf(EntityView view) => view.transform.position + Vector3.up * view.LabelHeight;

        static bool SameColour(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b;

        static void ShowAll(Move move)
        {
            foreach (var blow in move.Blows)
            {
                if (blow.Victim) blow.Head = HeadOf(blow.Victim);
                Show(blow);
            }
            move.Blows.Clear();
        }

        static void Show(Blow blow)
        {
            if (CombatFx.Instance != null) CombatFx.Instance.ShowBlow(blow.Victim, blow.Head, blow.Info, blow.Colour, blow.Effect, blow.From);
        }
    }
}
