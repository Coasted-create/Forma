using System.Numerics;

namespace Forma;

/// <summary>Normalized bounds within one specific game viewport. Never substitute the screen for a missing crop.</summary>
internal readonly record struct CharacterCrop(uint ViewportId, Vector2 Uv0, Vector2 Uv1)
{
    private static readonly string[] Ears = ["j_mimi_l", "j_mimi_r"];
    private static readonly string[] Tail = ["n_sippo_a", "n_sippo_b", "n_sippo_c", "n_sippo_d", "n_sippo_e"];
    internal Vector2 ViewportSize { get; init; }

    // The camera controller needs in-front projections even when the head is
    // offscreen. This measurement is for steering only, never for image capture.
    internal static FocusCamera.BodyFrame? MeasureFace(Vector2 viewportPos, Vector2 viewportSize,
        IReadOnlyDictionary<string, LiveBone> bones, Func<Vector3, Vector2?> project)
    {
        if (!(viewportSize.Y > 320 && viewportSize.X >= 128) ||
            !float.IsFinite(viewportPos.LengthSquared() + viewportSize.LengthSquared())) return null;
        foreach (var (left, right) in SurfaceTargets.EyePairs)
        {
            if (!bones.TryGetValue(left, out var l) || !bones.TryGetValue(right, out var r)) continue;
            float width = Vector3.Distance(l.World, r.World);
            if (!(width is > .01f and < .2f)) continue;
            var centre = (l.World + r.World) / 2;
            var radius = Vector3.UnitY * (width * .5f);
            if (project(centre + radius) is not { } top || project(centre - radius) is not { } bottom ||
                !float.IsFinite(top.LengthSquared() + bottom.LengthSquared()) || top.Y >= bottom.Y) continue;
            return new((top.Y - viewportPos.Y) / viewportSize.Y, (bottom.Y - viewportPos.Y) / viewportSize.Y,
                viewportSize.Y, viewportSize.X, ((top.X + bottom.X) * .5f - viewportPos.X) / viewportSize.X);
        }
        return null;
    }

    internal static CharacterCrop? Frame(bool fullBody, uint viewportId, Vector2 viewportPos, Vector2 viewportSize,
        IReadOnlyDictionary<string, LiveBone> bones, Func<LiveBone, Vector2?> project, string? feature = null)
    {
        if (feature != null && (fullBody || !ViewAngles.Feature(feature))) return null;
        if (viewportId == 0 || !float.IsFinite(viewportPos.LengthSquared() + viewportSize.LengthSquared()) ||
            viewportSize.X < 128 || viewportSize.Y < 128) return null;

        var min = viewportSize;
        var max = Vector2.Zero;
        bool invalid = false;
        void Include(Vector2 p)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        Vector2? Visible(string name)
        {
            if (bones.TryGetValue(name, out var bone) && bone.Name == name && project(bone) is { } screen)
            {
                var p = screen - viewportPos;
                if (p.X >= 0 && p.Y >= 0 && p.X < viewportSize.X && p.Y < viewportSize.Y) return p;
            }
            return null;
        }
        // A clipped core landmark invalidates the frame. Optional ears and tail
        // can extend an already safe body crop but never invalidate its core.
        Vector2? At(string name)
        {
            var p = Visible(name);
            if (p.HasValue) Include(p.Value);
            else if (bones.ContainsKey(name)) invalid = true;
            return p;
        }
        bool Fits(Vector2 lo, Vector2 hi)
        {
            var extent = hi - lo;
            return !invalid && lo.X >= 0 && lo.Y >= 0 && hi.X <= viewportSize.X && hi.Y <= viewportSize.Y &&
                extent.X >= 48 && extent.Y >= 48 && extent.X * extent.Y <= .4f * viewportSize.X * viewportSize.Y;
        }
        (Vector2 L, Vector2 R)? Pair(string stem)
        {
            if (!bones.ContainsKey(stem + "_l") || !bones.ContainsKey(stem + "_r")) return null;
            return At(stem + "_l") is { } l && At(stem + "_r") is { } r ? (l, r) : null;
        }
        static Vector2 Mid((Vector2 L, Vector2 R) pair) => (pair.L + pair.R) * .5f;

        if ((Pair("j_f_eye") ?? Pair("j_f_eyepuru") ?? Pair("j_f_mab")) is not { } eyes) return null;
        var noseTip = Pair("j_f_hana") is { } wings ? Mid(wings) : At("j_f_hana");
        if ((noseTip ?? At("j_f_uhana") ?? At("j_f_memoto")) is not { } nose) return null;
        var centre = Mid(eyes);
        float eyeSpan = Vector2.Distance(eyes.L, eyes.R);
        float noseSpan = Vector2.Distance(centre, nose);
        if (!fullBody)
        {
            var jaw = At("j_f_dago");
            var lips = Pair("j_f_dlip_01") ?? Pair("j_f_lip") ?? Pair("j_f_dmlip_01");
            var lower = jaw ?? (lips is { } lip ? Mid(lip) : At("j_f_ago"));
            var brows = Pair("j_f_mmayu") ?? Pair("j_f_mayu") ?? Pair("j_f_miken");
            var cheeks = Pair("j_f_hoho") ?? Pair("j_f_shoho") ?? Pair("j_f_dhoho");
            if (lower is not { } bottom || (brows == null && cheeks == null)) return null;

            // Both eyes can project to one point in profile. Use the vertical
            // span as a second ruler and orient the frame along the rolled head.
            float height = Vector2.Distance(bottom, centre);
            bool useLip = jaw == null && lips != null;
            float unit = Math.Max(eyeSpan, height * (useLip ? 1f : .72f));
            if (unit < 32 || height < unit * .45f || Math.Max(eyeSpan, noseSpan) < unit * .24f ||
                (noseTip != null && noseSpan < unit * .09f) || noseSpan > unit * 1.15f || Vector2.Distance(nose, bottom) < unit * .08f ||
                Vector2.Distance(min, max) > unit * 2.65f) return null;
            var down = (bottom - centre) / height;
            var across = new Vector2(down.Y, -down.X);
            var top = centre - down * (.87f * unit);
            var chin = bottom + down * ((useLip ? .52f : .14f) * unit);
            var mid = (top + chin) * .5f;
            var vertical = (chin - top) * .5f;
            var horizontal = across * unit;
            var radius = Vector2.SquareRoot(vertical * vertical + horizontal * horizontal);
            Include(mid - radius);
            Include(mid + radius);
            min -= new Vector2(unit * .16f);
            max += new Vector2(unit * .16f);

            if (feature != null)
            {
                // Detail requests are subrectangles of a valid portrait. A missing
                // landmark must never silently widen a request to the entire face.
                if (!Fits(min, max)) return null;
                var span = Vector2.Abs(eyes.L - eyes.R);
                var small = new Vector2(.48f, .43f) * unit;
                (Vector2? focus, Vector2 radiusPx) = feature switch
                {
                    "eyes" => (centre, span * .5f + small),
                    "lefteye" => (eyes.L, small),
                    "righteye" => (eyes.R, small),
                    "brows" when brows is { } pair => (Mid(pair), Vector2.Abs(pair.L - pair.R) * .5f + small),
                    "nose" when noseTip.HasValue => (nose - down * (.15f * unit), new Vector2(.50f, .55f) * unit),
                    "lips" when lips is { } mouth => (Mid(mouth), new Vector2(.68f, .44f) * unit),
                    "chin" when jaw.HasValue => (jaw.Value - down * (.20f * unit), new Vector2(.74f, .50f) * unit),
                    _ => ((Vector2?)null, Vector2.Zero)
                };
                if (focus is not { } target) return null;
                radiusPx = Vector2.Max(radiusPx, new Vector2(26));
                min = Vector2.Max(min, target - radiusPx);
                max = Vector2.Min(max, target + radiusPx);
            }
        }
        else
        {
            if (At("j_kao") is not { } head || At("j_kubi") == null || At("j_sebo_c") is not { } chest ||
                At("j_kosi") is not { } waist || Pair("j_ude_a") is not { } arms || Pair("j_ude_b") is not { } elbows ||
                Pair("j_te") is not { } hands || Pair("j_asi_a") is not { } legs || Pair("j_asi_b") is not { } knees ||
                Pair("j_asi_d") is not { } feet) return null;
            var toFeet = Mid(feet) - centre;
            float length = toFeet.Length();
            bool Detached((Vector2 L, Vector2 R) a, (Vector2 L, Vector2 R) b, float fraction)
                => Math.Max(Vector2.Distance(a.L, b.L), Vector2.Distance(a.R, b.R)) > length * fraction;
            if ((bones.ContainsKey("j_asi_e_l") || bones.ContainsKey("j_asi_e_r")) &&
                (Pair("j_asi_e") is not { } toes || Detached(feet, toes, .25f))) return null;
            if (length < 220 || eyeSpan > length * .2f || noseSpan > length * .15f ||
                Vector2.Distance(head, centre) > length * .18f || Vector2.Distance(centre, chest) > length * .42f ||
                Vector2.Distance(chest, waist) < length * .08f || Vector2.Distance(waist, centre) > length * .7f ||
                Detached((chest, chest), arms, .35f) || Detached(arms, elbows, .38f) || Detached(elbows, hands, .38f) ||
                Detached((waist, waist), legs, .3f) || Detached(legs, knees, .48f) || Detached(knees, feet, .48f) ||
                Vector2.Distance(min, max) > length * 1.55f) return null;
            Include(centre - toFeet * .065f);
            var across = new Vector2(toFeet.Y, -toFeet.X) * .085f;
            Include(chest - across);
            Include(chest + across);
            min -= new Vector2(length * .035f);
            max += new Vector2(length * .035f);
            if (!Fits(min, max)) return null;
            var (coreMin, coreMax) = (min, max);

            void Extend(Vector2 lo, Vector2 hi)
            {
                var start = Vector2.Max(Vector2.Zero, Vector2.Min(min, lo));
                var end = Vector2.Min(viewportSize, Vector2.Max(max, hi));
                if (Fits(start, end)) (min, max) = (start, end);
            }

            // Use only the character's own ear anchors. Some rigs have ear
            // bases but no tip controls, so allow a little extra headroom.
            bool ears = false;
            foreach (var name in Ears)
            {
                if (Visible(name) is not { } ear || Vector2.Distance(ear, head) > length * .21f) continue;
                ears = true;
                var margin = new Vector2(length * .045f);
                Extend(ear - margin, ear + margin);
            }
            // Walk outward from the waist. Never jump a missing, clipped or
            // detached joint to include a distant point with a matching name.
            var previous = waist;
            bool tail = false;
            IReadOnlyList<string> tailPath = TailChain.Path(bones) is { } path ? path : Tail;
            foreach (var name in tailPath)
            {
                if (Visible(name) is not { } joint || Vector2.Distance(joint, previous) > length * .24f ||
                    Vector2.Distance(joint, waist) > length * .72f) break;
                tail = true;
                Extend(joint, joint);
                bool tip = name == tailPath[^1];
                var margin = new Vector2(length * (tip ? .075f : .045f));
                Extend(joint - margin, joint + margin);
                if (tip)
                {
                    // Fur can carry on past the last pivot along the final segment.
                    var end = joint + (joint - previous) * .33f;
                    Extend(end - margin, end + margin);
                }
                previous = joint;
            }
            if (ears || tail)
            {
                var crown = centre - toFeet * .145f;
                Extend(crown, crown);
            }
            // Leave room for clothing outside the projected arms, including
            // when the camera rolls. This allowance is secondary to anatomy.
            var clothing = Vector2.Abs(new Vector2(toFeet.Y, -toFeet.X)) * .034f;
            Extend(coreMin - clothing, coreMax + clothing);
        }

        if (!Fits(min, max)) return null;
        return new CharacterCrop(viewportId, min / viewportSize, max / viewportSize) { ViewportSize = viewportSize };
    }
}
