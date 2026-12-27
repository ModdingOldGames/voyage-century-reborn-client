using System;
using System.Collections.Generic;
using OpenVCO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The 0.70 window titles, column headers and picture buttons whose English words are painted into the interface
    /// textures ("Warehouse", "Item Consignment", "1 Key Wardrobe"): no text table reaches them. This lists them by texture
    /// and cut (our transcription; no picture is stored here). In another language a copy of the cut is made at run time:
    /// the painted words are filled with the background of their pixel row and the translation is written in their place,
    /// in the colour of the original words and shrunk to their box. English keeps the original pictures untouched, and so
    /// does a caption without a translation. A language switch swaps the pictures of the open windows.
    /// </summary>
    public static class PaintedCaptions
    {
        /// <summary>How the painted words are removed: Light words on a darker ground (each pixel row takes its own dark
        /// tone), Dark words on parchment, Soft = light words on a mid-tone ground, Clear = the words stand on nothing,
        /// Plate = the picture is only a backing for the word (the letter buttons) and becomes a plain plate, Picture = the words
        /// lie over a picture: what is above them is mirrored down and darkened.</summary>
        enum M { Light, Dark, Soft, Clear, Plate, Picture }

        readonly struct C
        {
            public readonly string Text;
            public readonly int X, Y, W, H;
            public readonly M Mode;
            public readonly bool Wrap;

            /// <summary>The whole picture is the caption.</summary>
            public C(string text) { Text = text; X = Y = W = H = 0; Mode = M.Clear; Wrap = false; }

            /// <summary>A caption in a box of the picture (pixels from its top left).</summary>
            public C(string text, int x, int y, int w, int h, M mode = M.Light, bool wrap = false)
            { Text = text; X = x; Y = y; W = w; H = h; Mode = mode; Wrap = wrap; }
        }

        delegate void Put(params C[] captions);

        static readonly Dictionary<string, C[]> Table = new Dictionary<string, C[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Sprite> Made = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<Sprite, string> Originals = new Dictionary<Sprite, string>();
        static readonly Dictionary<string, Sprite> OriginalOf = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        static bool _hooked;

        /// <summary>The captions sharpen the 1:1 pictures a little: the copy has twice the pixels of the cut.</summary>
        const int Scale = 2;

        static Put Add(params string[] cuts) => captions => { foreach (string cut in cuts) Table[cut] = captions; };

        static PaintedCaptions()
        {
            Add("changecloth 0,0,48,21")(new C("Change Clothes", 2, 1, 44, 19, M.Light, true));
            Add("changearm 285,13,379,35", "changearm 394,13,488,35")(new C("Change Suit", 14, 0, 66, 22));
            Add("changearm 325,46,392,63", "changearm 325,70,392,87")(new C("1 Key Wardrobe", 2, 0, 63, 17));
            Add("changearm 411,50,496,63")(new C("1 Key Wardrobe"));
            Add("chatmenu 103,121,183,141", "chatmenu 103,141,183,161")(new C("Pick-up Mode"));
            Add("consortia 168,135,328,162", "consortia 168,178,328,205", "consortia 168,221,328,248", "consortia 500,49,660,76", "consortia 500,6,660,33", "consortia 500,92,660,119")(new C("Position Nomination", 15, 0, 130, 27));
            Add("consortia 168,264,328,291", "consortia 168,307,328,334", "consortia 168,350,328,377")(new C("Remove Member", 15, 0, 130, 27));
            Add("consortia 168,392,328,419", "consortia 168,435,328,462", "consortia 168,478,328,505")(new C("Member Recruitment", 15, 0, 130, 27));
            Add("consortia 168,49,328,76", "consortia 168,6,328,33", "consortia 168,92,328,119")(new C("Fleet Take-over", 15, 0, 130, 27));
            Add("consortia 2,135,162,162", "consortia 2,178,162,205", "consortia 2,221,162,248")(new C("Amend Tenet", 15, 0, 130, 27));
            Add("consortia 2,264,162,291", "consortia 2,307,162,334", "consortia 2,350,162,377")(new C("Guild Diplomacy", 15, 0, 130, 27));
            Add("consortia 2,392,162,419", "consortia 2,435,162,462", "consortia 2,478,162,505")(new C("Remove From the Fleet", 15, 0, 130, 27));
            Add("consortia 2,49,162,76", "consortia 2,6,162,33", "consortia 2,92,162,119")(new C("Contribution Transfer", 15, 0, 130, 27));
            Add("consortia 334,135,494,162", "consortia 334,178,494,205", "consortia 334,221,494,248")(new C("Guild Disbandment", 15, 0, 130, 27));
            Add("consortia 334,264,494,291", "consortia 334,307,494,334", "consortia 334,350,494,377")(new C("Quit the Guild", 15, 0, 130, 27));
            Add("consortia 334,392,494,419", "consortia 334,435,494,462", "consortia 334,478,494,505")(new C("Team Member Recruitment", 15, 0, 130, 27));
            Add("consortia 334,49,494,76", "consortia 334,6,494,33", "consortia 334,92,494,119", "consortia 500,264,660,291", "consortia 500,307,660,334", "consortia 500,350,660,377")(new C("Close Enrollment", 15, 0, 130, 27));
            Add("consortia 500,135,660,162", "consortia 500,178,660,205", "consortia 500,221,660,248")(new C("Remove the Team Member", 15, 0, 130, 27));
            Add("consortia 500,392,660,419", "consortia 500,435,660,462", "consortia 500,478,660,505")(new C("Fleet Disbandment", 15, 0, 130, 27));
            Add("consortia 666,135,826,162", "consortia 666,178,826,205")(new C("Amend the Bulletin", 15, 0, 130, 27));
            Add("consortia 666,221,828,248")(new C("Amend the Bulletin", 15, 0, 132, 27));
            Add("consortia 666,49,826,76", "consortia 666,6,826,33", "consortia 666,92,826,119")(new C("Quit the Fleet", 15, 0, 130, 27));
            Add("dealeraffair 2,136,162,163", "dealeraffair 2,179,162,206", "dealeraffair 2,222,162,249")(new C("Merchant Alliance's Power Rank", 15, 0, 130, 27));
            Add("dealeraffair 2,50,162,77", "dealeraffair 2,7,162,34", "dealeraffair 2,93,162,120")(new C("Merchant Alliance Diplomacy", 15, 0, 130, 27));
            Add("consortia 664,403,767,420")(new C("Fleet Bulletin"));
            Add("consortia 664,422,769,439")(new C("Fleet Take-over"));
            Add("consortia 769,403,874,420")(new C("Amend the Bulletin"));
            Add("consortia 769,422,874,439")(new C("Team Member Recruitment"));
            Add("consortia 874,403,976,420")(new C("Remove From the Fleet"));
            Add("dealerspirit 0,7,148,28")(new C("Merchant Alliance Tenet"));
            Add("dealerspirit 154,9,248,29")(new C("Fleet Members"));
            Add("dljm02 116,79,222,101", "dljm02 240,79,336,101", "dljm02 340,79,451,101", "dljm02 5,79,108,101")(new C("Enter"));
            Add("dljm02 15,132,145,154", "dljm02 167,132,305,154", "dljm02 305,132,445,154")(new C("Previous"));
            Add("dljm02 444,81,589,102", "dljm02 590,81,732,102", "dljm02 742,81,865,102", "dljm02 865,81,1007,102")(new C("Next"));
            Add("dljm02 124,38,222,63", "dljm02 239,38,331,63", "dljm02 340,38,443,63", "dljm02 5,38,108,63")(new C("Create"));
            Add("dljm02 461,38,567,62", "dljm02 570,38,674,62", "dljm02 679,38,764,62", "dljm02 777,38,880,62")(new C("Delete"));
            Add("dljm04 0,12,246,323")(new C("Account", 37, 96, 66, 20),
                new C("Password", 36, 138, 67, 20),
                new C("Save Account", 117, 200, 113, 20));
            Add("dljm04 199,351,246,368")(new C("Login"));
            Add("dljm04 199,369,246,384")(new C("Cancel"));
            Add("dljm07 46,10,500,498")(new C("Booth Items", 155, 4, 150, 22),
                new C("Item Name", 4, 37, 71, 20),
                new C("Item Name", 36, 89, 60, 18),
                new C("Price", 118, 89, 50, 18),
                new C("Remaining Number", 186, 89, 100, 18),
                new C("Player Name", 289, 89, 75, 18));
            Add("dljm09 31,16,485,173")(new C("Channel Management", 108, 4, 225, 22),
                new C("Choose a channel", 6, 66, 88, 22),
                new C("General Channel", 99, 65, 47, 22),
                new C("Public Channel", 147, 65, 45, 22),
                new C("Inter-city channel", 195, 65, 45, 22),
                new C("Guild", 248, 70, 34, 14),
                new C("Private", 294, 70, 42, 14),
                new C("Team", 344, 70, 34, 14),
                new C("Trade", 391, 70, 36, 14));
            Add("exitoffing 125,164,218,186", "exitoffing 125,194,218,216", "exitoffing 125,224,218,246")(new C("Go to the Open Sea", 11, 0, 71, 22));
            Add("exitoffing 6,164,99,186", "exitoffing 6,194,99,216", "exitoffing 6,224,99,246")(new C("Go to the Dock", 11, 0, 71, 22));
            Add("exitoffing 6,6,99,151")(new C("Please choose", 4, 5, 85, 19));
            Add("leaveexchange 632,21,687,38")(new C("Name"));
            Add("leaveexchange 687,21,758,38")(new C("Item Price"));
            Add("leaveexchange 717,0,802,21")(new C("Item Consignment"));
            Add("leaveexchange 758,21,829,39")(new C("Remaining Time"));
            Add("leaveexchange 829,21,884,39")(new C("Consigner"));
            Add("leaveexchange 884,21,920,39")(new C("Encrypt"));
            Add("leaveexchange 632,268,733,301", "leaveexchange 632,301,733,334", "leaveexchange 632,334,733,367")(new C("Purchase", 16, 0, 69, 33));
            Add("leaveexchange 742,268,834,294", "leaveexchange 742,294,834,320", "leaveexchange 742,320,834,346")(new C("Consign Items", 13, 0, 66, 26));
            Add("leaveexchange 932,226,1023,252", "leaveexchange 932,252,1023,278", "leaveexchange 932,278,1023,304")(new C("Price Change", 13, 0, 65, 26));
            Add("leaveexchange 834,169,916,241", "leaveexchange 834,97,916,169", "leaveexchange 916,97,998,169")(new C("Search", 18, 44, 47, 18));
            Add("logininserverlist 1,5,798,585")(new C("Select a Server", 322, 50, 145, 26),
                new C("Recommended New Servers", 48, 104, 102, 44),
                new C("Select a Server", 205, 180, 170, 24),
                new C("Record the servers you log onto often.", 162, 526, 175, 32));
            Add("loginjm9 29,22,483,459")(new C("Electronic Book", 130, 5, 195, 20),
                new C("Address Bar", 3, 37, 72, 16));
            Add("marinelist 166,469,277,485")(new C("Current/Max Population"));
            Add("marinelist 282,469,350,485")(new C("Close Join Guild"));
            Add("marinelist 4,469,85,485")(new C("Fleet List"));
            Add("marinelist 93,469,160,485")(new C("Fleet Name"));
            Add("part002 0,0,86,18", "part002 172,0,258,18", "part002 86,0,172,18")(new C("Re-sign in"));
            Add("part002 0,135,86,152")(new C("Command Interface"));
            Add("part002 0,156,80,168")(new C("Activate skill"));
            Add("part002 0,174,80,188")(new C("Body Language"));
            Add("part002 0,19,86,37", "part002 172,19,258,37", "part002 86,19,172,37")(new C("Display Settings"));
            Add("part002 0,197,80,211", "part002 180,197,262,211", "part002 88,197,171,211")(new C("Development Team"));
            Add("part002 0,217,80,230", "part002 180,217,262,230", "part002 88,217,171,230")(new C("Version Info"));
            Add("part002 0,38,86,57", "part002 172,38,258,57", "part002 86,38,172,57")(new C("Sound Check"));
            Add("part002 0,57,86,76", "part002 172,57,258,76", "part002 86,57,172,76", "part7 0,100,79,113")(new C("Chat Settings"));
            Add("part002 0,76,86,95", "part002 172,76,258,95", "part002 86,76,172,95")(new C("Game Features"));
            Add("part002 0,95,86,114", "part002 172,95,258,114", "part002 86,95,172,114")(new C("Leave"));
            Add("part002 135,152,223,169", "part002 224,152,313,169", "part002 316,152,402,169")(new C("Game Controls"));
            Add("part002 239,116,350,130")(new C("Figurehead's Power level"));
            Add("part002 261,1,349,16")(new C("Stall"));
            Add("part002 261,20,328,34")(new C("Item Directory"));
            Add("part002 261,38,349,52")(new C("New Release Bulletin"));
            // the booth window's wider cuts of the same words (BoothPanel): draw.ini cuts them off
            Add("part002 257,17,340,35")(new C("Item Directory"));
            Add("part002 257,38,360,52")(new C("New Release Bulletin"));
            Add("part002 257,98,358,114")(new C("Information Collection"));
            Add("part002 261,57,349,72")(new C("Sell"));
            Add("part002 261,78,349,94")(new C("Purchase"));
            Add("part002 261,99,349,113")(new C("Information Collection"));
            Add("part1 357,350,430,362")(new C("Commands"));
            Add("part1 357,362,430,375")(new C("Buddy List"));
            Add("part1 358,397,430,409")(new C("Ship Combination"));
            Add("part1 358,410,413,420")(new C("Dock"));
            Add("part7 0,55,80,67")(new C("Video Settings"));
            Add("part7 0,416,81,431")(new C("Stats"));
            Add("part7 0,435,81,450")(new C("Function Settings"));
            Add("ship 121,99,158,137")(new C("Grappling Only", 1, 4, 35, 32, M.Soft, true));
            Add("part1 357,375,431,387")(new C("Bargains"));
            Add("part1 357,386,423,398")(new C("Shipyard"));
            Add("part11 0,0,360,226")(new C("Message", 125, 28, 95, 22, M.Dark));
            Add("part11 0,226,53,265", "part11 108,226,158,265", "part11 158,226,210,265", "part11 53,226,106,265")(new C("Send", 4, 10, 44, 18, M.Plate));
            Add("part11 0,265,53,304", "part11 108,265,158,304", "part11 158,265,210,304", "part11 53,265,106,304")(new C("Save", 4, 10, 44, 18, M.Plate));
            Add("part11 0,304,53,342", "part11 108,304,158,342", "part11 158,304,210,342", "part11 53,304,106,342")(new C("Delete", 4, 10, 44, 18, M.Plate));
            Add("part11 0,350,53,387", "part11 108,350,158,387", "part11 158,350,210,387", "part11 53,350,106,387")(new C("Reply", 4, 3, 44, 18, M.Plate));
            Add("part18 14,222,62,254", "part18 164,222,213,254", "part18 63,222,113,254")(new C("Now", 19, 8, 29, 16, M.Clear));
            Add("part18 214,222,265,254", "part18 265,222,315,254", "part18 367,222,418,254")(new C("View", 1, 8, 29, 16, M.Clear));
            Add("part3 0,379,180,397")(new C("Do you really want to quit the game?"));
            Add("part4 0,199,89,212")(new C("Voyage Log"));
            Add("part4 0,2,77,27", "part4 79,2,156,27")(new C("Finding", 10, 5, 56, 18, M.Dark));
            Add("part4 0,30,71,56", "part4 78,30,157,56")(new C("Chronology", 7, 5, 62, 18, M.Dark));
            Add("part4 1,58,76,83", "part4 78,58,156,83")(new C("Current Quest", 10, 2, 55, 21, M.Dark));
            Add("part4 0,267,41,285", "part4 41,267,82,285")(new C("Level 1", 3, 0, 35, 18));
            Add("part4 0,286,41,303", "part4 41,286,82,303")(new C("Level 2", 3, 0, 35, 17));
            Add("part4 0,303,41,321", "part4 41,303,82,321")(new C("Level 3", 3, 0, 35, 18));
            Add("part4 0,322,41,340", "part4 41,322,82,340")(new C("Level 4", 3, 0, 35, 18));
            Add("part4 0,340,41,357")(new C("Level 5", 3, 0, 35, 17));
            Add("part4 123,267,164,286", "part4 82,267,123,286")(new C("Level 6", 3, 0, 35, 19));
            Add("part4 123,286,164,304", "part4 82,286,123,304")(new C("Level 7", 3, 0, 35, 18));
            Add("part4 123,304,164,321", "part4 82,304,123,321")(new C("Level 8", 3, 0, 35, 17));
            Add("part4 123,322,164,340", "part4 82,322,123,340")(new C("Level 9", 3, 0, 35, 18));
            Add("part4 123,340,164,357", "part4 82,340,123,357")(new C("Level 10", 3, 0, 35, 17));
            Add("part4 41,340,81,357")(new C("Level 5", 3, 0, 34, 17));
            Add("part6 0,127,81,140")(new C("Contribution Transfer"));
            Add("part6 0,142,81,156")(new C("Amend the Tenet"));
            Add("part6 0,158,81,171")(new C("Guild's Public"));
            Add("part6 0,220,81,233")(new C("Post Appointment"));
            Add("part6 0,235,81,249")(new C("Expel From the Guild"));
            Add("part6 0,266,81,280")(new C("Accept Members"));
            Add("part6 0,282,81,295")(new C("Guild Members"));
            Add("part6 0,298,39,311")(new C("Offer a Reward"));
            Add("part6 0,71,59,84")(new C("Exchange"));
            Add("part6 0,96,39,110")(new C("Confirm"));
            Add("part7 0,396,81,411")(new C("Ship's Attributes"));
            Add("part7 0,454,41,469")(new C("Warehouse"));
            Add("part7 0,70,80,83")(new C("Audio Settings"));
            Add("part7 0,85,80,98")(new C("Game Settings"));
            Add("part7 2,184,80,196")(new C("System Settings"));
            Add("part7 78,232,158,246")(new C("Interface"));
            Add("part8 19,103,114,132", "part8 19,45,114,73", "part8 19,74,114,102")(new C("Yes", 24, 4, 48, 22));
            Add("part8 19,132,114,161", "part8 19,161,114,190", "part8 19,190,114,218")(new C("No", 24, 4, 48, 22));
            Add("part8 20,414,96,428")(new C("Pick"));
            Add("riddlenum1 138,619,693,791")(new C("Welcome to the knowledge world!", 95, 58, 375, 26, M.Dark),
                new C("Voyage Century Quiz", 320, 85, 145, 19, M.Dark),
                new C("The number of questions you can answer is", 125, 120, 290, 18, M.Dark));
            Add("riddlenum2 0,827,555,1007")(new C("You have finished the quiz for today!", 55, 14, 390, 26, M.Soft),
                new C("The profession Exp you have obtained is:", 55, 53, 390, 18, M.Soft));
            Add("riddlenum2 554,868,645,990")(new C("You will obtain 10 lucky points.", 2, 36, 88, 68, M.Clear));
            Add("riddlenum2 645,868,736,990")(new C("You will obtain 5 lucky points.", 2, 36, 88, 68, M.Clear));
            Add("riddlenum2 736,868,827,990")(new C("Lets witness your success.", 2, 36, 88, 50, M.Clear));
            Add("riddlewnd 554,0,678,39", "riddlewnd 554,82,678,121")(new C("Confirm", 24, 0, 76, 39));
            Add("riddlewnd 554,40,678,81")(new C("Confirm", 24, 0, 76, 41));
            Add("riddlewnd 554,189,655,224", "riddlewnd 554,224,655,259", "riddlewnd 554,259,655,294")(new C("Total Rank", 7, 0, 87, 35));
            Add("sailorbar01 102,704,199,735", "sailorbar01 102,739,199,770", "sailorbar01 102,774,199,805")(new C("Total Rank", 7, 0, 83, 31));
            Add("sailorbar01 0,704,98,735", "sailorbar01 0,739,98,770", "sailorbar01 0,774,98,805")(new C("Rank for Each Round", 7, 0, 84, 31));
            Add("sailorbar01 0,660,163,701", "sailorbar01 166,660,329,701", "sailorbar01 332,660,495,701", "sailorbar01 498,660,661,701")(new C("Start Game", 24, 0, 115, 41));
            Add("riddlewnd 752,0,847,19")(new C("Answer"));
            Add("riddlewnd 847,0,963,19")(new C("Profession Exp"));
            Add("sailorbar01 1,27,778,657")(new C("Sailor's Bar", 302, 52, 164, 36));
            Add("crossarmy_ui 0,0,404,511")(new C("Imperial Guardian's Skills", 15, 0, 374, 511));
            Add("hunterskill_ui 0,0,404,511")(new C("Treasure Hunter Skill", 40, 4, 323, 18));
            Add("part32 0,0,512,512")(new C("Treasure Hunter Skill", 41, 4, 317, 23));
            Add("regiusarmyskill_ui 0,0,404,511")(new C("Royal Military Officer's Profession Skills", 20, 4, 364, 22));
            Add("searoverskill_ui 0,0,404,511")(new C("Caribbean Pirate's Profession Skills", 20, 4, 364, 22));
            Add("weapondealerskill_ui 0,0,404,511")(new C("Armed Businessman's Profession Skills", 40, 4, 323, 18));
            Add("sailorbar02 559,2,1016,455")(new C("Description", 60, 4, 337, 20));
            Add("task_navigation 0,0,364,463")(new C("Quest Guide", 112, 4, 150, 20));
            Add("workselect 4,4,699,552")(new C("Profession Selection", 245, 4, 212, 20),
                new C("Royal Military Officer", 44, 183, 88, 18),
                new C("He is a very high ranking military officer who is not only good with a gun but also good at land battles too.", 33, 230, 111, 164, wrap: true),
                new C("Sea Battle Strengths: Gunnery\nLand Battle Strengths: Sword", 33, 410, 111, 70, wrap: true),
                new C("Imperial Guardian", 174, 183, 88, 18),
                new C("The elite from the Imperial's army who is good with the falchion, the axe, the sword to name but a few. Although melee is his main strength, he can defeat enemies by using grappling tactics during sea battles too.", 163, 230, 111, 164, wrap: true),
                new C("Sea Battle Strengths: Grappling Battle\nLand Battle Strengths: Falchion, Sword, and Axe.", 163, 410, 111, 70, wrap: true),
                new C("Caribbean Pirate", 304, 183, 88, 18),
                new C("Roaming around the Caribbean, he considers killing to be his hobby. He is very good at melee battles, and has many attack tactics such as grappling, ramming, and short cannon attacks to defeat enemies during sea battles.", 293, 230, 111, 164, wrap: true),
                new C("Sea Battle Strengths: Short Distance Gunnery, grappling, and ramming.\nLand Battle Strengths: Falchion and Axe.", 293, 410, 111, 70, wrap: true),
                new C("Treasure Hunter", 434, 183, 88, 18),
                new C("He has the passion to explore every corner of the world to find treasure. But he also excels at long distance cannon attacks, mines, and ramming tactics. On the ground, he is a sharpshooter and smart enough to deal with all kinds of urgent matters.", 423, 230, 111, 164, wrap: true),
                new C("Sea Battle Strengths: Long Distance Gunnery, Mine, and Ramming.\nLand Battle Strengths: Gun Skill and Battle Reinforcements", 423, 410, 111, 70, wrap: true),
                new C("Armed Businessman", 564, 183, 88, 18),
                new C("He is good at defense. In addition, his main strength lies in repairing and enhancing ships, and healing sailors. On the ground, he is good at healing, assisting, and shooting.", 553, 230, 111, 164, wrap: true),
                new C("Sea Battle Strengths: Repair, sailor healing, ship enhancement.\nLand Battle Strengths: Gun, HP recovery, and Battle Reinforcements.", 553, 410, 111, 70, wrap: true));
            Add("part7 0,454,59,469")(new C("Warehouse"));
            // the round trip buttons beside the minimap (HudScreen btnLeaveGroup, btnTeleportBack)
            Add("part12 116,53,163,99", "part12 173,53,220,99")(new C("Leave", 4, 24, 40, 19, M.Picture, true));
            Add("part14 455,18,502,64")(new C("Leave", 4, 19, 40, 24, M.Picture, true));
            Add("part12 116,105,163,150", "part12 173,105,220,150")(new C("Teleport Back", 3, 14, 41, 28, M.Picture, true));
        }

        static string Key(string texture, int left, int top, int right, int bottom)
        {
            string name = texture.Replace('\\', '/');
            int slash = name.LastIndexOf('/'), dot = name.IndexOf('.', slash + 1);
            name = dot < 0 ? name.Substring(slash + 1) : name.Substring(slash + 1, dot - slash - 1);
            return name + " " + left + "," + top + "," + right + "," + bottom;
        }

        /// <summary>The cut in the chosen language: a repainted copy, or <paramref name="original"/> itself (English, a cut
        /// without painted words, or words no table translates).</summary>
        public static Sprite Localized(Sprite original, string texture, int left, int top, int right, int bottom, Func<(byte[] Rgba, int Width, int Height)> pixels)
        {
            if (original == null) return null;
            string key = Key(texture, left, top, right, bottom);
            if (!Table.TryGetValue(key, out var captions)) return original;
            if (!_hooked) { _hooked = true; Loc.Changed += Swap; }
            Originals[original] = key;
            OriginalOf[key] = original;
            Sources[key] = (pixels, left, top, right, bottom);
            return Now(key, captions);
        }

        static readonly Dictionary<string, (Func<(byte[] Rgba, int Width, int Height)> Pixels, int L, int T, int R, int B)> Sources =
            new Dictionary<string, (Func<(byte[], int, int)>, int, int, int, int)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The size a picture is drawn at: a repainted copy has twice the pixels of its cut.</summary>
        public static Vector2 Size(Sprite s)
            => s == null ? Vector2.zero : s.texture != null && s.texture.name.StartsWith("caption ", StringComparison.Ordinal) ? s.rect.size / Scale : s.rect.size;

        /// <summary>A cut handed out before, in the language of now.</summary>
        public static Sprite Now(Sprite original)
            => original != null && !Loc.IsEnglish && Originals.TryGetValue(original, out var key) ? Now(key, Table[key]) : original;

        static Sprite Now(string key, C[] captions)
        {
            var original = OriginalOf[key];
            if (Loc.IsEnglish) return original;
            string id = Loc.Language + " " + key;
            if (Made.TryGetValue(id, out var made) && made != null) return made;
            made = original;
            try
            {
                bool any = false;
                foreach (var c in captions) if (Loc.Tr(c.Text) != c.Text) any = true;
                if (any) made = Paint(key, captions) ?? original;
            }
            catch (Exception e) { Debug.LogWarning("[OpenVCO.UI] caption " + key + ": " + e.Message); }
            Made[id] = made;
            if (made != original) Originals[made] = key;
            return made;
        }

        /// <summary>After a language switch: the pictures of every window that exists change with it.</summary>
        static void Swap()
        {
            Sprite Of(Sprite s) => s != null && Originals.TryGetValue(s, out var key) ? Now(key, Table[key]) : s;
            foreach (var image in UnityEngine.Object.FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (image.sprite != null && Originals.ContainsKey(image.sprite)) image.sprite = Of(image.sprite);
            foreach (var button in UnityEngine.Object.FindObjectsByType<Selectable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var s = button.spriteState;
                s.highlightedSprite = Of(s.highlightedSprite); s.pressedSprite = Of(s.pressedSprite);
                s.selectedSprite = Of(s.selectedSprite); s.disabledSprite = Of(s.disabledSprite);
                button.spriteState = s;
            }
        }

        // ---- painting -------------------------------------------------------------------------------------------------

        static float Luminance(Color32 c) => (c.r * 0.3f + c.g * 0.59f + c.b * 0.11f) * c.a / 255f;

        static Sprite Paint(string key, C[] captions)
        {
            var source = Sources[key];
            var (rgba, tw, th) = source.Pixels();
            int left = Mathf.Clamp(source.L, 0, tw), top = Mathf.Clamp(source.T, 0, th);
            int w = Mathf.Clamp(source.R, 0, tw) - left, h = Mathf.Clamp(source.B, 0, th) - top;
            if (w <= 0 || h <= 0) return null;
            // the cut, rows from the top (the pixel source keeps Unity's bottom-up rows)
            var cut = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = ((th - 1 - top - y) * tw + left + x) * 4;
                cut[y * w + x] = new Color32(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
            }

            var inks = new Ink[captions.Length];
            for (int i = 0; i < captions.Length; i++) inks[i] = Erase(cut, w, h, captions[i]);

            int W = w * Scale, H = h * Scale;
            var big = new Color32[W * H];
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                big[y * W + x] = cut[y / Scale * w + x / Scale];
            for (int i = 0; i < captions.Length; i++) Write(big, W, H, captions[i], inks[i], w, h);

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "caption " + key, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var up = new Color32[big.Length];
            for (int y = 0; y < H; y++) Array.Copy(big, y * W, up, (H - 1 - y) * W, W);
            tex.SetPixels32(up);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0f, 1f), 100f * Scale, 0, SpriteMeshType.FullRect);
            sprite.name = OriginalOf[key].name;
            return sprite;
        }

        struct Ink { public Color32 Color; public float Height, CenterX, CenterY; public bool Dark; }

        /// <summary>Removes the painted words and returns their colour, height and middle.</summary>
        static Ink Erase(Color32[] cut, int w, int h, C c)
        {
            bool whole = c.W == 0;
            int x0 = whole ? 0 : Mathf.Clamp(c.X, 0, w), y0 = whole ? 0 : Mathf.Clamp(c.Y, 0, h);
            int x1 = whole ? w : Mathf.Clamp(c.X + c.W, 0, w), y1 = whole ? h : Mathf.Clamp(c.Y + c.H, 0, h);
            int bw = x1 - x0;
            var ground = new Color32[y1 - y0];
            var row = new Color32[bw];
            for (int y = y0; y < y1; y++)
            {
                if (c.Mode == M.Clear || c.Mode == M.Plate) continue;
                Array.Copy(cut, y * w + x0, row, 0, bw);
                Array.Sort(row, (a, b) => Luminance(a).CompareTo(Luminance(b)));
                float at = c.Mode == M.Dark ? 0.72f : c.Mode == M.Soft ? 0.35f : 0.22f;
                ground[y - y0] = row[(int)(at * (bw - 1))];
            }

            if (c.Mode == M.Picture)
            {
                // the brightest eighth of the box is the painted word
                var box = new List<Color32>();
                for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) box.Add(cut[y * w + x]);
                box.Sort((a, b) => Luminance(b).CompareTo(Luminance(a)));
                int n = Mathf.Max(1, box.Count / 8), r = 0, g = 0, b2 = 0;
                for (int i = 0; i < n; i++) { r += box[i].r; g += box[i].g; b2 += box[i].b; }
                const int Frame = 3;
                int above = Mathf.Max(1, y0 - Frame);
                for (int y = y0; y < y1; y++)
                {
                    int k = (y - y0) % (2 * above), from = k < above ? y0 - 1 - k : y0 - 2 * above + k;
                    for (int x = 2; x < w; x++)   // the letters run a little over the frame
                    {
                        var p = cut[from * w + x];
                        cut[y * w + x] = x == 2 || x == w - 1 ? p : new Color32((byte)(p.r * 0.6f), (byte)(p.g * 0.6f), (byte)(p.b * 0.6f), p.a);
                    }
                }
                return new Ink { Color = new Color32((byte)(r / n), (byte)(g / n), (byte)(b2 / n), 255), Height = y1 - y0, CenterX = (x0 + x1) / 2f, CenterY = (y0 + y1) / 2f };
            }

            // the ink: the pixels that stand out most from their row's ground
            var stand = new List<(float D, int X, int Y, Color32 C)>();
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                var p = cut[y * w + x];
                float d = c.Mode == M.Dark ? Luminance(ground[y - y0]) - Luminance(p) : Luminance(p) - Luminance(ground[y - y0]);
                if (d > 40f) stand.Add((d, x, y, p));
            }
            stand.Sort((a, b) => b.D.CompareTo(a.D));
            var ink = new Ink { Dark = c.Mode == M.Dark, Color = c.Mode == M.Dark ? new Color32(70, 35, 10, 255) : new Color32(240, 200, 70, 255), Height = y1 - y0, CenterX = (x0 + x1) / 2f, CenterY = (y0 + y1) / 2f };
            if (stand.Count > 8)
            {
                int top = Mathf.Max(4, stand.Count / 3);
                long r = 0, g = 0, b = 0;
                for (int i = 0; i < top; i++) { r += stand[i].C.r; g += stand[i].C.g; b += stand[i].C.b; }
                ink.Color = new Color32((byte)(r / top), (byte)(g / top), (byte)(b / top), 255);
                int minX = w, maxX = 0, minY = h, maxY = 0;
                foreach (var s in stand) { minX = Mathf.Min(minX, s.X); maxX = Mathf.Max(maxX, s.X); minY = Mathf.Min(minY, s.Y); maxY = Mathf.Max(maxY, s.Y); }
                if (c.Mode == M.Clear)
                {
                    ink.Height = maxY - minY + 1;
                    ink.CenterX = (minX + maxX + 1) / 2f;
                    ink.CenterY = (minY + maxY + 1) / 2f;
                }
            }

            if (c.Mode == M.Plate)
            {
                long r = 0, g = 0, b = 0; int n = 0;
                foreach (var p in cut) if (p.a > 200) { r += p.r; g += p.g; b += p.b; n++; }
                n = Mathf.Max(1, n);
                var plate = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                var edge = new Color32((byte)(plate.r * 0.55f), (byte)(plate.g * 0.55f), (byte)(plate.b * 0.55f), 255);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool inside = x >= 2 && x < w - 3 && y >= 5 && y < h - 6;
                    bool rim = inside && (x == 2 || x == w - 4 || y == 5 || y == h - 7);
                    cut[y * w + x] = !inside ? new Color32(0, 0, 0, 0) : rim ? edge : plate;
                }
                ink.Color = new Color32(58, 32, 10, 255); ink.Dark = true;
                ink.CenterX = w / 2f; ink.CenterY = h / 2f; ink.Height = 14;
                return ink;
            }
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                cut[y * w + x] = c.Mode == M.Clear ? new Color32(cut[y * w + x].r, cut[y * w + x].g, cut[y * w + x].b, 0) : ground[y - y0];
            return ink;
        }

        static Font _font;

        static Font Face()
        {
            if (Loc.Cjk) return VcoFonts.Get(VcoFonts.Face.ST16);
            if (_font != null) return _font;
            try { _font = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Times New Roman", "Liberation Serif", "DejaVu Serif", "Arial" }, 16); }
            catch (Exception) { _font = null; }
            return _font != null ? _font : _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        static float Measure(Font font, string text, int size)
        {
            font.RequestCharactersInTexture(text, size, FontStyle.Bold);
            float x = 0;
            foreach (char ch in text) if (font.GetCharacterInfo(ch, out var ci, size, FontStyle.Bold)) x += ci.advance;
            return x;
        }

        static List<string> Break(Font font, string text, int size, float width)
        {
            var lines = new List<string>();
            foreach (string part in text.Split('\n'))
            {
                string line = "";
                foreach (string word in Loc.Cjk ? Array.ConvertAll(part.ToCharArray(), ch => ch.ToString()) : part.Split(' '))
                {
                    string next = line.Length == 0 ? word : Loc.Cjk ? line + word : line + " " + word;
                    if (line.Length > 0 && Measure(font, next, size) > width) { lines.Add(line); line = word; }
                    else line = next;
                }
                lines.Add(line);
            }
            return lines;
        }

        /// <summary>Writes the translation into the box: as tall as the painted words, smaller when it is too wide, on two
        /// lines where the box is high enough, and squeezed as a last resort.</summary>
        static void Write(Color32[] big, int W, int H, C c, Ink ink, int w, int h)
        {
            string text = Loc.Tr(c.Text);
            var font = Face();
            if (font == null || string.IsNullOrEmpty(text)) return;
            float boxW = (c.W == 0 ? w : Mathf.Min(c.W, w - c.X)) * Scale - 2f, boxH = (c.W == 0 ? h : Mathf.Min(c.H, h - c.Y)) * Scale;
            int largest = Mathf.RoundToInt(Mathf.Clamp(c.Wrap ? 12f : Mathf.Min(ink.Height * 1.05f, 17f), 11f, 17f) * Scale), least = Mathf.RoundToInt((Loc.Cjk ? 9f : 7.5f) * Scale);
            var lines = new List<string> { text.Replace("\n", " ") };
            int size = largest;
            for (; size >= least; size--)
            {
                bool fits = Measure(font, lines[0], size) <= boxW && size * 1.1f <= boxH + 6;
                if (fits && !c.Wrap) break;
                bool may = c.Wrap || boxH >= 20 * Scale && size <= 10 * Scale;
                if (!may) continue;
                var broken = Break(font, text, size, boxW);
                bool wide = false;
                foreach (string l in broken) if (Measure(font, l, size) > boxW) wide = true;
                if (!wide && broken.Count * size * 1.12f <= boxH) { lines = broken; break; }
            }
            size = Mathf.Max(size, least);
            float widest = 1f;
            foreach (string l in lines) widest = Mathf.Max(widest, Measure(font, l, size));
            float squeeze = Mathf.Min(1f, boxW / widest);

            var ink2 = Coverage(font, lines, size, squeeze, out int mw, out int mh);
            float x0 = c.W == 0 ? 0 : c.X, y0 = c.W == 0 ? 0 : c.Y;
            bool corner = c.Wrap && c.Mode != M.Picture;
            float left = corner ? x0 * Scale : ink.CenterX * Scale - mw / 2f, top = corner ? y0 * Scale : ink.CenterY * Scale - mh / 2f;
            left = Mathf.Clamp(left, x0 * Scale, Mathf.Max(x0 * Scale, x0 * Scale + boxW + 2 - mw));
            top = Mathf.Clamp(top, 0, Mathf.Max(0, H - mh));
            int ox = Mathf.RoundToInt(left), oy = Mathf.RoundToInt(top);
            if (!ink.Dark)
                for (int y = 0; y < mh; y++) for (int x = 0; x < mw; x++)
                {
                    // a dark rim of one screen pixel, as the painted words have
                    float a = 0;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int sx = x + dx, sy = y + dy;
                        if (sx >= 0 && sy >= 0 && sx < mw && sy < mh) a = Mathf.Max(a, ink2[sy * mw + sx]);
                    }
                    Blend(big, W, H, ox + x, oy + y, new Color32(0, 0, 0, 255), a * 0.85f);
                }
            for (int y = 0; y < mh; y++) for (int x = 0; x < mw; x++) Blend(big, W, H, ox + x, oy + y, ink.Color, ink2[y * mw + x]);
        }

        static void Blend(Color32[] big, int W, int H, int x, int y, Color32 c, float a)
        {
            if (a <= 0.01f || x < 0 || y < 0 || x >= W || y >= H) return;
            var b = big[y * W + x];
            float ba = b.a / 255f, oa = a + ba * (1 - a);
            byte Mix(byte s, byte d) => (byte)Mathf.Clamp(Mathf.RoundToInt((s * a + d * ba * (1 - a)) / oa), 0, 255);
            big[y * W + x] = new Color32(Mix(c.r, b.r), Mix(c.g, b.g), Mix(c.b, b.b), (byte)Mathf.RoundToInt(oa * 255f));
        }

        /// <summary>The lines as a coverage map (rows from the top), drawn with the font's own texture.</summary>
        static float[] Coverage(Font font, List<string> lines, int size, float squeeze, out int w, out int h)
        {
            foreach (string l in lines) font.RequestCharactersInTexture(l, size, FontStyle.Bold);
            float widest = 1, step = size * 1.12f;
            foreach (string l in lines) widest = Mathf.Max(widest, Measure(font, l, size) * squeeze);
            w = Mathf.CeilToInt(widest) + 4;
            h = Mathf.CeilToInt(step * lines.Count) + 4;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var before = RenderTexture.active;
            RenderTexture.active = rt;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, w, 0, h);
            GL.Clear(true, true, Color.black);
            font.material.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(Color.white);
            for (int i = 0; i < lines.Count; i++)
            {
                float x = lines.Count > 1 && lines.Count <= 3 ? (w - Measure(font, lines[i], size) * squeeze) / 2f : 2f;
                float baseline = Mathf.Round(h - 2 - step * i - size * 0.86f);
                foreach (char ch in lines[i])
                {
                    if (!font.GetCharacterInfo(ch, out var ci, size, FontStyle.Bold)) continue;
                    float l = x + ci.minX * squeeze, r = x + ci.maxX * squeeze, b = baseline + ci.minY, t = baseline + ci.maxY;
                    GL.TexCoord(ci.uvBottomLeft); GL.Vertex3(l, b, 0);
                    GL.TexCoord(ci.uvTopLeft); GL.Vertex3(l, t, 0);
                    GL.TexCoord(ci.uvTopRight); GL.Vertex3(r, t, 0);
                    GL.TexCoord(ci.uvBottomRight); GL.Vertex3(r, b, 0);
                    x += ci.advance * squeeze;
                }
            }
            GL.End();
            GL.PopMatrix();
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            read.Apply(false);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(rt);
            var px = read.GetPixels32();
            UnityEngine.Object.Destroy(read);
            var map = new float[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) map[y * w + x] = px[(h - 1 - y) * w + x].r / 255f;
            return map;
        }
    }
}
