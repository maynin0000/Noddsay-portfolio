using System;
using Noddsay.Motion;
using UnityEditor;

namespace Noddsay.Editor
{
    internal static class MotionKeyboardBindingsAsset
    {
        public const string Path = "Assets/_Project/Settings/MotionKeyboardBindings.asset";
        public static MotionKeyboardBindings Load()
        {
            var asset = AssetDatabase.LoadAssetAtPath<MotionKeyboardBindings>(Path);
            if (asset == null) throw new InvalidOperationException("Assign a keyboard bindings asset: " + Path);
            if (!asset.Validate(out var error)) throw new InvalidOperationException(error);
            return asset;
        }
    }
}
