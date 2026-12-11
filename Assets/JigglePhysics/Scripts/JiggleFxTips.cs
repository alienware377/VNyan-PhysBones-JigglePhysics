using System.Collections.Generic;

namespace JigglePhysics
{
    // The "?" texts of the Extra effects panel. Plain words about what you SEE on the model, then
    // what higher and lower do, then which other settings it works together with.
    public partial class JigglePhysicsPlugin
    {
        static Dictionary<string, string> BuildFxTips()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();

            d["entry"] = "Opens a side panel with extra effects for the bone or group shown at the top: rope, shakes and jerks, idle sway, settle bounce, and three extras. "
                + "Every one is off until you switch its green light on. "
                + "Works together with: Copy / paste & groups (below): they copy these settings too.";

            // ---- rope
            d["rope"] = "A rope or whip. Motion that starts at this bone rolls down the bones below it like a wave, bounces off the end and runs back up. "
                + "The green light turns it on. It needs bones below this one (a hair strand or tail), otherwise you only see a small wave. "
                + "Works together with: Bounce (main window): it shapes the swing that gets passed down.";
            d["rope.strength"] = "How much of this bone's swing is passed down the line. Higher: the bones below swing as much as this one, or more. Lower: they hardly move. 0 = nothing is passed on. "
                + "Too high looks like a whip gone wild. "
                + "Works together with: Weight and Bounce (main window): a bigger swing gives the rope more to pass on.";
            d["rope.dampDown"] = "How much motion is lost on each step from the root to the tip. Higher: the wave fades fast and only the first bones move. Lower: it reaches the tip almost as strong as it started. 0 = no loss. "
                + "Works together with: Strength (Rope): a high strength can make up for a high loss.";
            d["rope.dampBack"] = "How much motion is lost on the way back from the tip to the root. The wave bounces off the end and runs back up. Higher: the bounce dies out fast. 1 = no bounce at all. "
                + "Lower: you see the motion come back up the line a moment later. "
                + "Works together with: Tip weight (Rope): a heavy end sends back a bigger bounce.";
            d["rope.waveAmplitude"] = "How big the S shaped wave rolling down the line is, in degrees of bend for each bone. It shows even when nothing moves and grows when the model moves. "
                + "Higher: bigger waves, 10 or more looks like a snake. 0 = no wave. "
                + "Works together with: Wave speed and Wave length (Rope): they set how quick and how long the waves are.";
            d["rope.waveSpeed"] = "How fast the wave travels from the root to the tip, and how fast motion is handed down the line. Higher: it zips down. Lower: a slow, lazy ripple. "
                + "Works together with: Tension (Rope): a tighter rope is faster still.";
            d["rope.waveLength"] = "How long one wave is, counted in bones. Higher: long gentle curves, about one bend over the whole line. Lower: short ripples with several bends at once. "
                + "Works together with: Wave speed (Rope): together they set how often the line wobbles.";
            d["rope.tension"] = "How tight the rope is pulled. Higher: motion travels faster, the waves are smaller and the line stays straighter. Lower: a loose, floppy line with bigger, slower bends. "
                + "Works together with: Wave speed (Rope): tension adds to it.";
            d["rope.tipWeight"] = "How heavy the end of the line is. Higher: the last bones swing wider and a little later, like a weight on a string. 0 = every bone is alike. "
                + "Works together with: Damping down the line (Rope): a heavy end can win back what the loss takes away.";

            // ---- shakes and jerks
            d["shakes"] = "Small shakes, medium shakes and big jerks that happen while this bone moves at a speed you choose (the range below). Each size has its own switch, strength, how often and how long. "
                + "The green light turns it on. "
                + "Works together with: Pull and Stiffness (main window): they change how far a big jerk swings.";
            d["shakes.range"] = "Two markers on one bar. Shakes only happen while the bone's movement speed is between them (the shaded part). The thin line is the speed right now, so move your model and set the markers by eye. "
                + "The bar goes up to 3 meters a second. "
                + "Works together with: Outside the range instead (below): it turns the range around.";
            d["shakes.outside"] = "On: shakes happen when the speed is below the left marker or above the right one, so a model that stands still shakes too. Off: only between the markers. "
                + "Works together with: the two markers above: they say where the range is.";
            d["shakes.small"] = "Quick little tremors, like a light shiver. The green light turns small shakes on or off. "
                + "Works together with: Rope (Extra effects): the rope hands a shake down the bones below.";
            d["shakes.small.strength"] = "How far a small shake tilts the bone. Higher: easier to see. 0 = nothing. At the top it is a few degrees, about a finger's width on a short bone. "
                + "Works together with: How often (Small shakes): both set how busy it looks.";
            d["shakes.small.often"] = "How many small shakes happen each second while the speed is in the range. Higher: a steady buzz. Lower: now and then. "
                + "Works together with: How long (Small shakes): long shakes that come often run into each other.";
            d["shakes.small.seconds"] = "How long each small shake lasts, in seconds. Higher: the trembling goes on longer before it fades. Lower: a short twitch. "
                + "Works together with: How often (Small shakes): together they set how much of the time it trembles.";
            d["shakes.medium"] = "Clear wobbles, like a bump while walking. The green light turns medium shakes on or off. "
                + "Works together with: Rope (Extra effects): the rope hands a shake down the bones below.";
            d["shakes.medium.strength"] = "How far a medium shake tilts the bone. Higher: a bigger wobble. 0 = nothing. At the top it is about ten degrees. "
                + "Works together with: How often (Medium shakes): both set how busy it looks.";
            d["shakes.medium.often"] = "How many medium shakes happen each second while the speed is in the range. Higher: a wobble nearly all the time. Lower: one every few seconds. "
                + "Works together with: How long (Medium shakes): long shakes that come often run into each other.";
            d["shakes.medium.seconds"] = "How long each medium shake lasts, in seconds. Higher: it wobbles on for longer before it fades. Lower: a short wobble. "
                + "Works together with: How often (Medium shakes): together they set how much of the time it wobbles.";
            d["shakes.big"] = "Sudden pulls, as if the bone were yanked and then swung back. The green light turns big jerks on or off. "
                + "Works together with: Bra limiter and Bra Angle (main window): the cap still holds, so a jerk never goes past it.";
            d["shakes.big.strength"] = "How hard a big jerk pulls the bone. Higher: a longer yank. 0 = nothing. At the top it is a hard snap, up to the Bra Angle cap. "
                + "Works together with: Pull and Stiffness (main window): a stiff bone is yanked less far.";
            d["shakes.big.often"] = "How many big jerks happen each second while the speed is in the range. Higher: one after another. Lower: a rare surprise, about one in two seconds or less. "
                + "Works together with: How long (Big jerks): long jerks that come often run into each other.";
            d["shakes.big.seconds"] = "How long one pull takes, in seconds. Shorter: a sharp snap. Longer: a slow tug. "
                + "Works together with: Strength (Big jerks): a long pull also lets the bone swing back while it is still pulled, so it goes less far.";

            // ---- idle sway
            d["sway"] = "A gentle breathing motion that never stops, even when your model stands still. It is added on top of the normal jiggle. The green light turns it on. "
                + "Works together with: Calm while moving (below): it can fade the sway while the bone moves.";
            d["sway.strength"] = "How far the bone leans back and forth. Higher: a bigger, easier to see breath. Lower: barely there. 0 = nothing. At the top it is about four degrees.";
            d["sway.speed"] = "How quick the sway is. Higher: fast, like quick breathing. Lower: a slow rocking. The slowest is one rock about every 6 seconds.";
            d["sway.upDown"] = "Which way it sways. All the way left: side to side. All the way right: up and down, like breathing. The middle does both. "
                + "It is measured along your model, so it stays right when the model turns.";
            d["sway.calm"] = "On: the sway fades out while the bone is moving, so it only shows when you stand still. Off: it carries on all the time, on top of other movement.";

            // ---- settle bounce
            d["settle"] = "A springy overshoot when movement stops. When the bone stops after moving, it carries on a little the way it was going, then wobbles and calms down. The green light turns it on. "
                + "It needs movement to react to, so it does nothing on a model that never moves.";
            d["settle.strength"] = "How far it overshoots after a stop. Higher: a bigger bounce. 0 = nothing. A fast move that stops hard gives a bigger bounce than a slow one.";
            d["settle.springiness"] = "How many wobbles you see before it calms down. Higher: several bounces in a row. Lower: one soft bounce and done.";
            d["settle.speed"] = "How quick the wobble is. Higher: a quick jitter. Lower: a slow, lazy bounce.";
            d["settle.sensitivity"] = "How easily a stop is noticed. Higher: even slow moves that stop make it bounce. Lower: only fast moves that stop suddenly do.";

            // ---- the three extras
            d["mix"] = "How much of the jiggle you see. At 100% it is the full jiggle. At 0% the bone just follows the animation, with no jiggle at all. The green light turns it on. "
                + "Works together with: every other slider: it scales the whole result, the rope included.";
            d["mix.amount"] = "The share of the jiggle that is used. Lower: calmer and closer to the plain animation. 0% = no jiggle at all. 100% = as normal.";
            d["follow"] = "How much of the whole model's movement (walking, hopping, turning on the spot) this bone feels. At 100% it is the normal amount. The green light turns it on. "
                + "Works together with: Pull and Damping (main window): they decide how long the lag lasts.";
            d["follow.amount"] = "Higher: the bone lags and flings more when the model moves. Lower: it stays closer to the body. 0% = it ignores the model's movement and only reacts to gravity and its own bending. "
                + "100% = normal. 200% = twice as much.";
            d["axes"] = "Choose which ways the bone may swing, measured along your model (so it keeps working when the model turns). The green light turns it on. Lower a slider to block that way. "
                + "Works together with: Bra limiter (main window): that cap still holds as well.";
            d["axes.upDown"] = "How freely the bone swings up and down. 100% = free. Lower: it swings less that way. 0% = it cannot move up or down at all.";
            d["axes.sideToSide"] = "How freely the bone swings left and right. 100% = free. Lower: it swings less that way. 0% = it cannot move sideways at all.";
            d["axes.frontBack"] = "How freely the bone swings forward and back. 100% = free. Lower: it swings less that way. 0% = it cannot move forward or back at all.";

            return d;
        }
    }
}
