namespace OpenVCO.UI
{
    /// <summary>
    /// Which of 0.70's large ship pictures (TEXTURES/interface/icon/2001NN, 64 x 64) shows a ship model. The three ships between
    /// level 10 and 11 have none of their own: 0.70 draws them on the hulls 2011016, 2011023 and 2011027 (ini/objects/20110NN.ini)
    /// and gives their deeds the Photo of those, so they show those ships' pictures.
    /// </summary>
    public static class ShipPictures
    {
        /// <summary>The NN of the picture, 0 for what is no ship. <paramref name="standIn"/>: the 0.70 hull one of our own ships
        /// stands in for, 0 for a 0.70 ship.</summary>
        public static int Number(int model, int standIn = 0)
        {
            if (standIn != 0) model = standIn;
            int kind = model / 1000, number = model % 1000;
            if (kind != 2011 && kind != 6011) return 0; // a hull, or its small twin on the world map
            return number == 47 ? 16 : number == 48 ? 23 : number == 49 ? 27 : number;
        }
    }
}
