using System;
using OpenVCO.UI;

namespace OpenVCO.ClientChecks
{
    /// <summary>The question of a shop belongs to the article that was clicked (ShopQuestion, ItemPickup.ChangedUnderHand).</summary>
    static class ShopQuestionChecks
    {
        public static void Run(Action<bool, string> check)
        {
            const string violin = "violin", wool = "wool";
            var q = new ShopQuestion();
            check(!q.Answers(21, 5, violin, false, false), "shop: an answer without a click asks nothing");
            q.Click(21, 5, violin, 10f);
            check(q.Answers(21, 5, violin, false, false), "shop: the answer to a click asks");
            check(!q.Answers(21, 5, violin, false, false), "shop: one click, one question");

            q.Click(21, 5, violin, 10f);
            q.Forget(); // the player went on to sell wool
            check(!q.Answers(21, 5, violin, true, true), "shop: a late answer does not replace the sale question (Violin for Wool)");
            q.Click(21, 5, violin, 10f);
            check(!q.Answers(21, 5, violin, true, false), "shop: an answer does not replace a box that is open");

            q.Click(21, 4, wool, 10f);
            check(!q.Answers(21, 4, violin, false, false), "shop: another article in the clicked place is not asked about");
            check(!q.Answers(21, 5, violin, false, false), "shop: the answer for another place is not asked about");

            q.Click(21, 4, wool, 10f);
            check(!q.Overdue(10.5f, wool) && q.Overdue(10.7f, wool) && !q.Overdue(11f, wool), "shop: without an answer the client asks once by itself");
            check(!q.Answers(21, 4, wool, true, false), "shop: a later answer leaves a typed amount alone");
            check(q.Answers(21, 4, wool, true, true), "shop: a later answer corrects the limit of the untouched question");
            q.Click(21, 4, wool, 10f);
            q.Overdue(10.7f, wool);
            check(!q.Answers(21, 4, wool, false, false), "shop: a later answer does not reopen a closed question");
            q.Click(21, 4, wool, 10f);
            check(!q.Overdue(10.7f, violin), "shop: no question of our own about another article");
            q.Click(21, 4, wool, 10f);
            q.Refused();
            check(!q.Overdue(10.7f, wool), "shop: no question after a refusal in words");

            check(ShopQuestion.Named("Buy 21 5 7", violin) == "Buy 21 5 7 violin", "shop: the purchase names its article");
            check(ShopQuestion.Named("Buy 21 5 7", "") == "Buy 21 5 7", "shop: a purchase without a key stays as it was");
            check(ItemPickup.ChangedUnderHand(5.2f, 5f) && !ItemPickup.ChangedUnderHand(4f, 5f), "cells: a click on an article that came after the press does nothing");
        }
    }
}
