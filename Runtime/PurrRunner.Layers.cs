namespace PurrNet.Cheetah.Unity
{
    // An object's layer as the match has it (notes/csharp/layers.md). Where the game's simulated C# reads or sets
    // `gameObject.layer`, the schema has UnityEngine.Layer, which an entity has where its object isn't on Default or
    // its code set the layer; a shown GameObject is put on its entity's layer where the two differ, so a camera's
    // culling mask, Unity's own queries and plain C# see the layer the match's code gave it. An entity without the
    // component leaves its GameObject's layer as its prefab, its scene or a view rule's prefab has it. Put back as the
    // GameObject is let go (Home), so the next entity it shows starts on its file's. Where the game reads no layer,
    // the schema has no such component and none of this runs.
    public sealed unsafe partial class PurrRunner
    {
        // The schema's UnityEngine.Layer and its `value`'s place in a row; -1 where it has none
        int layerType = -1, layerValue;

        void LayerBound()
        {
            layerType = -1;
            var type = schema?.TypeIndex("UnityEngine.Layer") ?? -1;
            var t = schema?.Type(type);
            var value = t?.Field("value");
            if (value == null || value.offset + 4 > t.size) return;
            layerType = type;
            layerValue = (int)value.offset;
            asked[ownerOf[type]] = true;
        }

        // Each shown GameObject whose entity has a layer on it, where it isn't: one test of an int a row of the
        // component's, which only the entities off Default and those the code moved have
        void LayerPlaced(int count)
        {
            if (layerType < 0) return;
            var n = packet.Rows((uint)layerType, out var stride, out var entities, out var values);
            if (values == null) return;
            for (var k = 0; k < n; k++)
            {
                var e = entities[k];
                if (e >= (uint)count) continue;
                var view = byRow[e];
                var layer = *(int*)(values + (long)k * stride + layerValue);
                if (view == null || (uint)layer > 31) continue; // The match keeps none outside Unity's 32
                var shown = view.Object;
                if (ReferenceEquals(shown, null)) view.Object = shown = view.gameObject;
                if (shown.layer == layer) continue;
                if (!view.LayerMoved)
                {
                    view.LayerMoved = true;
                    view.HomeLayer = shown.layer;
                }
                shown.layer = layer;
            }
        }

        // A GameObject let go is back on its file's layer
        static void LayerHome(PurrEntity view)
        {
            if (!view.LayerMoved) return;
            view.LayerMoved = false;
            view.gameObject.layer = view.HomeLayer;
        }
    }
}
