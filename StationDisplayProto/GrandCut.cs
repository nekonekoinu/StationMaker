using System.Collections.Generic;
using Game.Simulation;
using StationStudio;
using Unity.Mathematics;
using V3 = System.Numerics.Vector3;
using TooltipColor = Game.UI.Tooltip.TooltipColor;
using static StationDisplayProto.Chinese;

namespace StationDisplayProto
{
    // The classic hall over a cutting: it stands on the ground beside it, on both sides, with steps before its doors. The game levels the ground
    // under all of it to that of the square before its front.
    public partial class StationToolSystem
    {
        /// <summary>The classic hall for the tracks looked at when it stands over them: over a cutting it always lies along them.</summary>
        private ClassicForm FormOver(Layout plan)
        {
            ClassicForm c = Settings.ClassicOver;
            if (!m_Dug) return c.Over(plan);
            c.Along = true;
            c.Plain = Settings.ClassicRear == 1;
            return c.Over(plan);
        }

        private const float SameGround = 0.5f;       // by how much the ground at its front and at its back may differ for doors on both sides

        /// <summary>The ground before the front and behind, from the track.</summary>
        private (float Street, float Behind) Levels(float track, int front)
        {
            (float left, float right) = m_Site.Street.Value;
            float Seen(float y) => math.round((y - track) * 100f) / 100f;
            return (Seen(front > 0 ? right : left), Seen(front > 0 ? left : right));
        }

        /// <summary>Why there can be no steps and doors at the back as well; (null, null) when there can.</summary>
        private static (string Ja, string En) NoBack(float street, float behind)
        {
            float apart = math.abs(behind - street);
            if (apart > SameGround + 0.005f) return ($"地面の高さが正面側と {apart:0.0} m 違います（{SameGround:0.0} m まで）", En($"the ground there is {apart:0.0} m higher or lower than at the front (at most {SameGround:0.0} m)"));
            if (behind > StationStudio.Cut.Deepest) return ("地面が高すぎます", En("the ground is too high there"));
            return StationStudio.Cut.FloorOver(math.max(street, behind)) - behind > GrandHall.MostSteps ? ("地面が低すぎて、石段を付けられません", En("the ground there is too low for the steps")) : (null, null);
        }

        /// <summary>The plan with room for this hall and its steps, and from here on the squares where the ground beside it is. "back": are there doors at the back; null: when there can be.</summary>
        private Layout FitDug(ClassicForm form, Alignment bent, Layout plan, int front, bool? back = null)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            float rise = 0.2f;
            Layout r = plan;
            for (int i = 0; i < 4; i++)
            {
                // how far out the squares are goes with the steps, and those with the ground at the squares
                r = GrandHall.Fit(plan, form, rise);
                m_Site.Street = (SquareBeside(ref heights, bent, r, -1), SquareBeside(ref heights, bent, r, 1));
                (float street, float behind) = Levels(bent.Origin.Y, front);
                if (!(back ?? NoBack(street, behind).Ja == null)) behind = street;
                float next = math.clamp(StationStudio.Cut.FloorOver(math.max(street, behind)) - math.min(street, behind), 0.2f, GrandHall.MostSteps);
                if (math.abs(next - rise) < 0.02f) break;
                rise = next;
            }
            return r;
        }

        private static float SquareBeside(ref TerrainHeightData heights, Alignment bent, Layout plan, int side)
        {
            float sum = 0f;
            for (int i = 0; i <= 2; i++)
                for (int j = -2; j <= 2; j++)
                    sum += TerrainUtils.SampleHeight(ref heights, F(StationShape.ToMap(bent, bent.Map(new V3(side * math.lerp(plan.SquareX0, plan.SquareX1, i / 2f), 0f, j / 2f * Walkways.LotWidth * 4f)))));
            return sum / 15f;
        }

        /// <summary>Why this one cannot stand here over a cutting; (null, null) when it can. m_Site.Street is that of this one.</summary>
        private (string Ja, string En) DugFits(ClassicForm form, Alignment own, Alignment bent, Layout fitted, int front)
        {
            float side = math.min(-own.Z0, own.Z1), least = form.Ends + 0.3f + 6.7f;
            if (side < least) return ($"ホームの端に近すぎます（両側に {least:0} m ずつのホームが必要です）", En($"it is too close to the end of the platforms ({least:0} m of platform is needed on each side)"));
            if (!form.Follows(bent, 0f)) return ($"線路のカーブが、長さ {form.Ends * 2f:0} m の駅舎には急すぎます", En($"the track curves too sharply for a hall {form.Ends * 2f:0} m long"));
            if (!form.Flat(bent, 0f)) return ($"線路の坂が、長さ {form.Ends * 2f:0} m の駅舎には急すぎます", En($"the track is too steep for a hall {form.Ends * 2f:0} m long"));
            TerrainHeightData heights = m_Terrain.GetHeightData();
            if (!heights.isCreated) return (null, null);
            System.Numerics.Matrix4x4 frame = GrandHall.Frame(bent);
            (float left, float right) = m_Site.Street.Value;
            float outer = GrandHall.OuterOf(fitted), face = outer + 13.2f, ground = front > 0 ? right : left, steps = GrandHall.Run(math.clamp(StationStudio.Cut.FloorOver(ground - bent.Origin.Y) - (ground - bent.Origin.Y), 0.2f, GrandHall.MostSteps));
            float rear = form.Plain ? face - 4f : face;
            var places = new List<float3>();
            var tracks = new Survey(bent);
            foreach (int g in new[] { -1, 1 })
                // with the steps before its front: the game levels all of that
                for (float x = StationStudio.Cut.Wall(fitted, g) + 1.5f, end = g == front ? face + steps + 1f : rear + 0.3f; x <= end; x += 2f)
                    for (float z = -form.Ends - 0.3f; z <= form.Ends + 0.3f; z += 3f)
                    {
                        float3 p = F(StationShape.ToMap(bent, V3.Transform(new V3(g * x, 0f, z), frame)));
                        float d = TerrainUtils.SampleHeight(ref heights, p) - ground;
                        p.y = ground;
                        if (math.abs(d) > 2f) return ($"建物の場所の地面が、駅前の広場より {math.abs(d):0.0} m {(d > 0f ? "高く" : "低く")}なっています（2 m まで）", En($"the ground there is {math.abs(d):0.0} m {(d > 0f ? En("above") : En("below"))} the plaza in front (at most 2 m)"));
                        if (x > StationStudio.Cut.Wall(fitted, g) + 4f || !OnOwnTrack(tracks, fitted, p)) places.Add(p);
                    }
            Site.Thing there = m_Site.At(places);
            if (there == Site.Thing.Nothing) there = Through(bent, front > 0 ? -rear : -face, front > 0 ? face : rear, form.Ends + 0.3f, StationStudio.Cut.FloorOver(ground - bent.Origin.Y));
            return there == Site.Thing.Nothing ? (null, null) : there == Site.Thing.Building ? ("建物があります", En("a building is in the way")) : ("道路や線路があります", En("a road or track is in the way"));
        }

        /// <summary>Has the hall room with its front on this side? "why" is for the first side asked about.</summary>
        private bool DugFits(Alignment own, Alignment bent, Layout plan, int front, bool? back, out Layout fitted, ref (string Ja, string En) why)
        {
            fitted = FitDug(m_Classic, bent, plan, front, back);
            (string Ja, string En) here = DugFits(m_Classic, own, bent, fitted, front);
            if (why.Ja == null) why = here;
            return here.Ja == null;
        }

        /// <summary>As WideOver, over a cutting.</summary>
        private Layout WideDug(Alignment line, Alignment bent, Layout plan)
        {
            if (!GrandHall.CanLie(plan, m_Classic))
            {
                float now = plan.Tracks[plan.Tracks.Length - 1] - plan.Tracks[0], most = GrandHall.WidestBroad;
                Refuse($"線路全体の幅が広すぎて、クラシック駅舎を掘割の上に建てられません。幅を {most:0} m 以内にするか（今は {now:0.0} m）、モダン駅舎を選んでください",
                    En($"The total width of the tracks is too large for a classic hall over a trench. Reduce it to {most:0} m or less (now {now:0.0} m), or choose \"Modern station\""));
                return plan;
            }
            int front = m_Prefer;       // most likely; PrepareDug looks again when it is settled
            if (front == 0)
            {
                Layout there = FitDug(m_Classic, bent, plan, 1, false);
                m_Site.Gate = true;
                try { front = Nearer(bent, there); }
                finally { m_Site.Gate = false; }
            }
            (string Ja, string En) why = default;
            if (DugFits(line, bent, plan, front, null, out Layout fitted, ref why)) return fitted;
            if (DugFits(line, bent, plan, -front, null, out fitted, ref why))
            {
                if (m_Prefer != 0 && !m_Guessed) TellNotThere(why.Ja, why.En);
                m_Prefer = -front;
                m_Guessed = true;
                return fitted;
            }
            RefuseSize(m_Classic.Ends * 2f, why);
            return FitDug(m_Classic, bent, plan, front);
        }

        /// <summary>What is in the way of the steps on this side, and by how much the ground there is not as they need it.</summary>
        private Site.Thing StepsOn(Alignment line, Layout plan, int side, float ground, float rise, out float uneven)
        {
            System.Numerics.Matrix4x4 frame = GrandHall.Frame(line);
            bool plain = m_Classic.Plain && side != m_Fore;
            float face = GrandHall.OuterOf(plan) + (plain ? 8.9f : 13.2f), half = plain ? 10.3f : m_Classic.Ends - 8f;
            TerrainHeightData heights = m_Terrain.GetHeightData();
            uneven = 0f;
            var places = new List<float3>();
            for (float x = face + 1f; x <= face + GrandHall.Run(math.max(rise, 0.1f)) + 1f; x += 1.5f)
                for (float z = -half; z <= half; z += 2f)
                {
                    float3 p = F(StationShape.ToMap(line, V3.Transform(new V3(side * x, 0f, z), frame)));
                    if (heights.isCreated) uneven = math.max(uneven, math.abs(TerrainUtils.SampleHeight(ref heights, p) - ground));
                    p.y = ground;
                    places.Add(p);
                }
            return places.Count == 0 ? Site.Thing.Nothing : m_Site.At(places);
        }
        private int m_Fore;     // the front it is being made for

        /// <summary>
        /// As PrepareCut: the floor of the hall is right over the ground before its front. "back" goes when there can be no doors on that side. The squares
        /// were looked for before the front was known, and with it the height of the steps: here they are where they will be.
        /// </summary>
        private void PrepareDug(Survey survey, Alignment own, Alignment line, Layout plan, int front, ref bool back, ref float depth)
        {
            TerrainHeightData heights = m_Terrain.GetHeightData();
            m_Fore = front;
            float track = line.Origin.Y;
            Layout last = FitDug(m_Classic, line, plan, front, back);
            (float street, float behind) = Levels(track, front);
            float Floor() => StationStudio.Cut.FloorOver(math.max(street, behind));
            if (back)
            {
                (string Ja, string En) why = NoBack(street, behind);
                float uneven = 0f;
                Site.Thing thing = why.Ja == null ? StepsOn(line, plan, -front, track + behind, math.min(GrandHall.MostSteps, Floor() - behind), out uneven) : Site.Thing.Nothing;
                if (thing != Site.Thing.Nothing) why = thing == Site.Thing.Building ? ("石段の場所に建物があります", En("a building is in the way of the steps")) : ("石段の場所に道路や線路があります", En("a road or track is in the way of the steps"));
                else if (uneven > 1f) why = ($"地面との段差が {uneven:0.0} m あります。ならすと付けられます", En($"the ground height differs by {uneven:0.0} m; it can be added once the ground is level"));
                if (why.Ja != null) { back = false; m_NoExit = why; }
                else
                {
                    m_Site.Gate = true;
                    try { back = Behind(line, last = GrandHall.Fit(plan, m_Classic, Floor() - math.min(street, behind)), front, out depth); }
                    finally { m_Site.Gate = false; }
                }
                if (!back)
                {
                    depth = Walkways.FullDepth;
                    m_Uneven = false;
                    last = FitDug(m_Classic, line, plan, front, false);
                    street = Levels(track, front).Street;
                }
            }
            if (!back) behind = street;      // it is levelled there
            m_CutFloor = Floor();
            bool fine = true;
            if (math.max(street, behind) > StationStudio.Cut.Deepest)
            {
                Refuse($"駅舎の周りの地面が高すぎます（線路から {math.max(street, behind):0.0} m、{StationStudio.Cut.Deepest:0.0} m まで）", En($"The ground at the hall is too high ({math.max(street, behind):0.0} m above the track, at most {StationStudio.Cut.Deepest:0.0} m)"));
                fine = false;
            }
            else if (m_CutFloor - street > GrandHall.MostSteps)
            {
                float least = StationSpec.UsualFloor - GrandHall.MostSteps;
                Refuse($"クラシック駅舎には掘割が浅すぎます（駅前の地面は線路より {street:0.0} m 高く、{least:0.0} m 以上必要です）。線路を下げるか、モダン駅舎を選んでください", En($"The trench is too shallow for a classic hall (the ground in front is {street:0.0} m above the track; at least {least:0.0} m is needed). Lower the track or choose \"Modern station\""));
                fine = false;
            }
            else if (m_Allowed)
            {
                // it may be another side than WideDug thought of
                (string Ja, string En) why = default;
                if (DugFits(own, line, plan, front, back, out _, ref why))
                {
                    why = default;
                    last = GrandHall.Fit(plan, m_Classic, m_CutFloor - math.min(street, behind));
                    m_Site.Gate = true;
                    try { if (m_Site.OnSquare(line, last, front) != Site.Thing.Nothing) why = ("前の広場（16 m × 8 m）の場所に、道路や建物があります", En("a road or building is in the way of the plaza in front of it (16 m × 8 m)")); }
                    finally { m_Site.Gate = false; }
                }
                if (why.Ja != null) RefuseSize(m_Classic.Ends * 2f, why);
            }
            if (!fine) { street = math.clamp(street, StationSpec.UsualFloor - GrandHall.MostSteps, StationStudio.Cut.Deepest); behind = street; m_CutFloor = Floor(); }      // to show something
            (ulong near, ulong far) = survey.Together(plan);
            m_Banks = new Cut(street, behind, Bank(ref heights, line, plan, 1), Bank(ref heights, line, plan, -1), line.Length, near: near, far: far);
        }
    }
}
