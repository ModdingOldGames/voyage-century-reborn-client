namespace OpenVCO.UI
{
    /// <summary>
    /// The warning that the provisions run low: 0.70's state icon of the barrels with the red arrow (objstate.ini [Other_00001000],
    /// interface/state/victimize.tga; "Provision Insufficient, please replenish as soon as possible..."), shown by the role class while
    /// SupplyDay is below 3. Ours (2027-01-01): it shows earlier, from about ten minutes before the food runs out at the present
    /// sail; the server decides that and sends the minutes left as SupplyMinutes (ProvisionWatch), 0 while there is no need. Until 0.4.0 an empty slot frame stood there instead (player report, 2027-01-01).
    /// </summary>
    public static class Provisions
    {
        public const string Property = "SupplyDay", Minutes = "SupplyMinutes", Icon = "Other_00001000";

        /// <summary>days: the server's SupplyDay, -1 when it has not come yet. None left is 0 and warns as well. minutes: its
        /// SupplyMinutes, above 0 while the early warning stands.</summary>
        public static bool Low(bool atSea, int days, int minutes) => atSea && (days >= 0 && days < 3 || minutes > 0);
    }
}
