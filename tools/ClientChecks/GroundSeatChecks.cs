using System;
using OpenVCO.World;

namespace OpenVCO.ClientChecks
{
    /// <summary>Weapons put away while their owner sits (World/GroundSeat).</summary>
    static class GroundSeatChecks
    {
        public static void Run(Action<bool, string> check)
        {
            check(GroundSeat.Hides(false, "sitting0", 0f, false) && GroundSeat.Hides(true, "sitting0", .5f, false), "sitting on the ground: neither an axe on the back nor a sword at the hip is shown");
            check(!GroundSeat.Hides(false, "sitting0", 0f, true) && !GroundSeat.Hides(true, "sitting0", 0f, true) && !GroundSeat.Hides(false, "sitting7", 0f, false), "sitting on a chair: both stay");
            check(!GroundSeat.Hides(false, "standing0", .5f, false) && !GroundSeat.Hides(false, null, 0f, false), "standing: both stay");
            check(GroundSeat.Hides(false, "sitdown1", .8f, false) && !GroundSeat.Hides(false, "sitdown1", .1f, false) && !GroundSeat.Hides(true, "sitdown1", .8f, false), "sitting down: a long weapon goes before it reaches the ground");
            check(GroundSeat.Hides(false, "standup1", .1f, false) && !GroundSeat.Hides(false, "standup1", .9f, false), "standing up: it comes back near the end");
        }
    }
}
