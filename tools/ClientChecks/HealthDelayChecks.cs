using System;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>The health bar that waits for the blade (World/HealthDelay): it never shows less than the truth, and is the truth as soon
    /// as no blow is under way, whatever came in between.</summary>
    static class HealthDelayChecks
    {
        public static void Run(Action<bool, string> check)
        {
            object foe = new object(), other = new object();
            bool Is(float a, float b) => Math.Abs(a - b) < 1e-5f;

            var bar = new HealthDelay(); float health = 1f;
            float Shown(float time) => health + bar.More(foe, health, time);
            var one = bar.Hold(foe, health, 0f); check(Is(Shown(0f), 1f), "health bar: nothing taken yet");
            health = .7f; check(Is(Shown(.1f), 1f), "health bar: the blade is on its way, the bar stays");
            check(Is(bar.More(other, .4f, .1f), 0f), "health bar: another target shows its own health");
            bar.Land(one); check(Is(Shown(.9f), .7f), "health bar: it falls when the blade arrives");

            // three attackers, the second strikes last
            health = 1f; var a = bar.Hold(foe, health, 1f); health = .9f; var b = bar.Hold(foe, health, 1.1f); health = .6f; var c = bar.Hold(foe, health, 1.2f); health = .55f;
            check(Is(Shown(1.3f), 1f), "health bar: three blows of three people under way"); bar.Land(a); check(Is(Shown(1.4f), .9f), "health bar: the first has landed");
            bar.Land(c); check(Is(Shown(1.5f), .85f), "health bar: the third lands before the second"); bar.Land(b); check(Is(Shown(1.6f), .55f), "health bar: all have landed, the true value");

            // healed while a blow is under way, and a blow that was not kept back
            health = .5f; a = bar.Hold(foe, health, 2f); health = .3f; health = .8f; check(Shown(2.1f) >= .8f && Shown(2.1f) <= 1f, "health bar: healed in between, never less than the truth"); bar.Land(a); check(Is(Shown(2.2f), .8f), "health bar: healed, the true value after it");
            a = bar.Hold(foe, health, 3f); health = .6f; health = .4f; bar.Land(a); check(Is(Shown(3.1f), .4f), "health bar: a wound by something else in between");

            // felled; a miss; a blow nobody ever showed
            a = bar.Hold(foe, health, 4f); health = 0f; check(Is(Shown(4.1f), .4f), "health bar: felled, but the blade is still on its way"); bar.Land(a); check(Is(Shown(4.2f), 0f), "health bar: empty when it lands");
            health = .5f; a = bar.Hold(foe, health, 5f); check(Is(Shown(5.1f), .5f), "health bar: a miss takes nothing"); bar.Land(a);
            bar.Hold(foe, health, 6f); health = .2f; check(Is(Shown(6f + HealthDelay.Longest + .1f), .2f), "health bar: a blow that never lands is forgotten");

            // at random: always between the truth and full, and true in the end
            var dice = new Random(5); bool fine = true; var under = new System.Collections.Generic.List<HealthDelay.Taken>(); health = 1f; float now = 10f;
            for (int i = 0; i < 20000; i++)
            {
                now += .05f;
                switch (dice.Next(5))
                {
                    case 0: under.Add(bar.Hold(foe, health, now)); health = Math.Max(0f, health - .01f * dice.Next(30)); break;
                    case 1: if (under.Count > 0) { int k = dice.Next(under.Count); bar.Land(under[k]); under.RemoveAt(k); } break;
                    case 2: health = Math.Min(1f, health + .01f * dice.Next(20)); break;
                    case 3: health = Math.Max(0f, health - .005f * dice.Next(10)); break;
                    case 4: if (dice.Next(8) == 0) { foreach (var u in under) bar.Land(u); under.Clear(); fine &= Is(Shown(now), health); } break;
                }
                float shown = Shown(now); fine &= shown >= health - 1e-5f && shown <= 1.00001f;
            }
            check(fine, "health bar: 20,000 random blows, heals and wounds: never below the truth, true whenever no blow is under way");
        }
    }
}
