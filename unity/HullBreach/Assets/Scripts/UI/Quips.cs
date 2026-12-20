using UnityEngine;

namespace HullBreach.UI
{
    /// <summary>
    /// Every throwaway joke in the game, in one place so they're easy to add to: title screen
    /// splashes, crew nicknames, downed screen lines, end screen lines and the Botsone PA. The
    /// art is janky and the game knows it.
    /// </summary>
    public static class Quips
    {
        public static readonly string[] Splash =
        {
            "Now with hands!",
            "The hands are better now. We don't talk about before.",
            "Lasers, because real guns were too hard to animate.",
            "Hard hats in space. Don't ask.",
            "Four airlocks. Zero safety inspections.",
            "Built to hold. Mostly.",
            "Not responsible for clipping.",
            "The drones are repo men. You're behind on payments.",
            "Tested on at least two people.",
            "Your crewmates are doing their best.",
            "If it T-poses, that's a feature.",
            "Botsone Industries thanks you for your unpaid labor.",
            "Do not lick the reactor.",
            "Contains real physics. Some of it.",
            "Ragdolls included at no extra charge.",
            "The models are free and it shows.",
            "Rated E for Eventually Works.",
            "Shoot your friends. It's funny when they're down.",
        };

        /// <summary>What the crew manifest calls each slot, by join order.</summary>
        public static readonly string[] Nicknames =
        {
            "THE NEW GUY", "TEMP", "ON PROBATION", "SOMEONE'S NEPHEW", "FORMER ACCOUNTANT", "UNPAID INTERN", "GARY", "NO REFERENCES",
        };

        public static readonly string[] NotReady =
        {
            "SUITING UP", "FINDING THEIR HAT", "STILL LOADING", "PUTTING PANTS ON", "READING THE WAIVER",
        };

        public static readonly string[] Downed =
        {
            "Your suit locked up. A crewmate can get you back on your feet.",
            "Lie there and think about what you did.",
            "A crewmate can get you up. Whether they will is between you and them.",
            "Yell until somebody revives you. It works in real life too.",
            "On the bright side, you're a ragdoll now.",
            "Your suit has filed a claim on your behalf. It was denied.",
        };

        public static readonly string[] Won =
        {
            "The whole crew made it out. Botsone Industries will never know it was gone.",
            "Everybody made it. Nobody's getting a raise.",
            "Full crew extracted. HR has been notified, for some reason.",
            "All hands accounted for. Even the weird looking ones.",
        };

        public static readonly string[] Lost =
        {
            "The whole crew is down. The repo drones log your gear, your suits and your dignity as company property.",
            "Everyone's down. The hull goes quiet again. It's honestly relieved.",
            "Total crew loss. Botsone will be sending a strongly worded invoice.",
        };

        public static readonly string[] Pa =
        {
            "Reminder that this hull was built to hold. Please stop proving otherwise.",
            "The repo drones are not hostile. They are disappointed.",
            "Hard hats must be worn at all times, including in vacuum, which we're aware of.",
            "Today's lunch is cancelled. So is tomorrow's. So is the company.",
            "Any contractor seen walking through a wall will be billed for the wall.",
            "Please do not fire lasers at the posters. They are load bearing.",
            "Morale is up four percent. Morale is a number we made up.",
            "This message was recorded in 2094. If you can hear it, please leave.",
            "Unauthorised salvage will be prosecuted. We just haven't worked out how.",
            "A Botsone hull never breaks. It just develops openings.",
            "Your hands are company property. Please return them in the shape you found them.",
            "If you can read this, you are standing too close to the speaker.",
            "Lying face down in a corridor is not a recognised break position.",
            "Employee of the month is still vacant. Try harder.",
        };

        /// <summary>A stable number for a string on every machine (string.GetHashCode isn't promised to be).</summary>
        public static int Key(string s)
        {
            int h = 17;
            foreach (char c in s ?? "") h = unchecked(h * 31 + c);
            return h & 0x7fffffff;
        }

        public static string Pick(string[] from) => from[Random.Range(0, from.Length)];

        /// <summary>The same pick on every machine for the same key, for things the whole crew sees.</summary>
        public static string Pick(string[] from, int key) => from[((key % from.Length) + from.Length) % from.Length];
    }
}
