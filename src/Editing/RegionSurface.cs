using System.Numerics;

namespace Forma;

internal sealed partial class SurfacePicker
{
    // Unlike the sculpt brush, a feature is not limited to the neighbourhood
    // of the clicked triangle. Include seams and disconnected left/right meshes.
    internal void ProjectRegion(RegionMask mask, HighlightRegion region, SurfaceHit? hit, SurfaceFilter filter,
        IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest, IReadOnlyDictionary<string, LiveBone> pose,
        Vector3 direction, Func<Vector3, Vector2?> project)
    {
        if (!float.IsFinite(direction.LengthSquared()) || direction.LengthSquared() < 1e-8f) return;
        direction = Vector3.Normalize(direction);
        for (int i = 0; i < _meshes.Count && !mask.Full; i++)
        {
            var mesh = _meshes[i];
            // A rigid accessory never defines the shape of the underlying feature.
            if (region.IsAnatomical ? mesh.Part == "hair" : i != hit?.Mesh) continue;
            if (mesh.Part != "face" && region.Bone is { } bone && AnatomyGroups.IsHeadRoot(bone)) continue;
            mesh.SelectRegion(region, filter, rest, pose);
            if (!mesh.HasRegion) continue;
            mesh.Pose(rest, pose);
            mesh.Project(mask, direction, project);
        }
        // A feature can be hidden by an entirely different group or mesh,
        // e.g. the far iris behind the bridge of the nose in profile.
        if (!region.IsAnatomical || mask.Full || mask.Min.X > mask.Max.X) return;
        foreach (var mesh in _meshes)
        {
            if (mesh.Part != "face") continue;
            if (!mesh.HasRegion) mesh.Pose(rest, pose);
            mesh.ProjectCover(mask, direction, project);
            if (mask.CoverLimit) return;
        }
    }

    private sealed partial class Skin
    {
        public string Part => _part;
        private readonly HighlightRegion[] _regions;
        private readonly bool[] _inRegion;
        private readonly List<Block> _regionBlocks = [];
        public bool HasRegion => _regionBlocks.Count != 0;
        private float[]? _regionWeights;
        private HighlightRegion _cached;

        // Reuse the static weight map until region membership changes. Skinning
        // and projection remain live so that head movement and drags follow the model.
        internal void SelectRegion(HighlightRegion region, SurfaceFilter filter,
            IReadOnlyDictionary<string, (Vector3 Position, Quaternion Rotation)> rest, IReadOnlyDictionary<string, LiveBone> pose)
        {
            bool changed = _cached != region, any = false;
            for (int i = 0; i < _names.Length; i++)
            {
                var name = _names[i];
                bool selected = _regions[i] == region && filter.Allows(name) && rest.ContainsKey(name) && pose.ContainsKey(name);
                any |= selected;
                changed |= selected != _inRegion[i];
                _inRegion[i] = selected;
            }
            if (!changed) return;
            _cached = region;
            _regionBlocks.Clear();
            if (!any) return;
            var weights = _regionWeights ??= new float[_bind.Length];
            bool trimCheek = region.Kind is "nose" or "upperLip" or "lowerLip" or "lowerLid" or "upperLid";
            for (int v = 0; v < _bind.Length; v++)
            {
                float sum = 0, cheek = 0;
                for (int j = v * _slots; j < (v + 1) * _slots; j++)
                {
                    var bone = _bones[j];
                    if (bone >= _inRegion.Length || _weights[j] <= 0) continue;
                    if (_inRegion[bone]) sum += _weights[j];
                    else if (trimCheek && _regions[bone].Kind == "cheeks") cheek += _weights[j];
                }
                float edge = Math.Clamp((cheek - .2f) / .4f, 0, 1);
                weights[v] = Math.Min(1, sum) * (1 - edge * edge * (3 - 2 * edge));
            }
            foreach (var block in _blocks)
                for (int i = block.Start; i < block.End; i++)
                    if (weights[_indices[i]] >= .025f)
                    {
                        _regionBlocks.Add(block);
                        break;
                    }
        }

        internal void Project(RegionMask mask, Vector3 direction, Func<Vector3, Vector2?> project)
        {
            mask.BeginMesh(_bind.Length);
            foreach (var block in _regionBlocks)
                ProjectBlock(block, mask, direction, project, _regionWeights);
        }

        internal void ProjectCover(RegionMask mask, Vector3 direction, Func<Vector3, Vector2?> project)
        {
            // Both block lists follow the same spatial order. Only visit
            // additional blocks which can cast a shadow on the selected area.
            int next = 0;
            bool started = false;
            foreach (var block in _blocks)
            {
                if (mask.CoverLimit) return;
                if (next < _regionBlocks.Count && block.Start == _regionBlocks[next].Start)
                {
                    next++;
                    continue;
                }
                if (!PosedBounds(block, out var min, out var max) || !mask.CanCover(min, max, direction, project)) continue;
                if (!started) { mask.BeginMesh(_bind.Length); started = true; }
                ProjectBlock(block, mask, direction, project, null);
            }
        }

        private void ProjectBlock(Block block, RegionMask mask, Vector3 direction, Func<Vector3, Vector2?> project, float[]? weights)
        {
            for (int i = block.Start; i < block.End; i += 3)
            {
                if (mask.Full || weights == null && mask.CoverLimit) return;
                int ia = _indices[i], ib = _indices[i + 1], ic = _indices[i + 2];
                var a = Point(ia);
                var b = Point(ib);
                var c = Point(ic);
                if (mask.Project(ia, a, project) is not { } pa || mask.Project(ib, b, project) is not { } pb ||
                    mask.Project(ic, c, project) is not { } pc) continue;
                var depth = new Vector3(Vector3.Dot(a, direction), Vector3.Dot(b, direction), Vector3.Dot(c, direction));
                if (weights == null && !mask.Overlaps(pa, pb, pc, depth)) continue;
                mask.Add(pa, pb, pc, weights == null ? Vector3.Zero : new(weights[ia], weights[ib], weights[ic]), depth);
            }
        }
    }
}
