using System;
using System.IO;
using Unity.InferenceEngine;
using UnityEditor;
using UnityEngine;

namespace Noddsay.Editor
{
    /// <summary>
    /// 웃음 점수 모델(Resources/Models/SmileFerPlus.sentis)을 만든다. 한 번 만들어 저장소에 올려 두었으니 모델을 바꿀 때만 쓴다.
    /// FER+ 표정 모델(emotion-ferplus-8.onnx, ONNX Model Zoo, MIT, Microsoft FER+ 데이터로 학습: 64×64 흑백 얼굴 → 감정 8가지) 앞에
    /// 흑백 변환(0.299R + 0.587G + 0.114B, 0~255)을, 뒤에 확률(softmax)을 붙이고 가중치를 fp16으로 줄여(35 → 약 17MB) 저장한다.
    /// 입력은 BlazeUtils.SampleImageAffine이 채우는 (1, 64, 64, 3) sRGB 0~1, 출력은 (1, 8) 확률(0 무표정 · 1 행복 · 2 놀람 · 3 슬픔 · 4 화남 · 5 역겨움 · 6 두려움 · 7 경멸).
    /// 원본 onnx(35MB)는 저장소에 올리지 않는다. 다시 만들 때만 아래에서 받아 Assets 아래(예: Assets/_Local)에 두고 메뉴를 실행한다.
    ///   https://github.com/onnx/models/raw/main/validated/vision/body_analysis/emotion_ferplus/model/emotion-ferplus-8.onnx
    /// </summary>
    public static class SmileModelBuilder
    {
        public const string OutputPath = "Assets/_Project/Resources/Models/SmileFerPlus.sentis";

        [MenuItem("noddsay/Motion/Build Smile Model (FER+)")]
        public static void Build()
        {
            var guids = AssetDatabase.FindAssets("emotion-ferplus-8");
            ModelAsset source = null;
            foreach (var g in guids)
            {
                source = AssetDatabase.LoadAssetAtPath<ModelAsset>(AssetDatabase.GUIDToAssetPath(g));
                if (source != null) break;
            }
            if (source == null) throw new InvalidOperationException("emotion-ferplus-8.onnx를 Assets 아래에 두고 다시 실행해 주세요(주소는 이 파일 주석).");

            var fer = ModelLoader.Load(source);
            var graph = new FunctionalGraph();
            var rgb = graph.AddInput<float>(new TensorShape(1, 64, 64, 3), "face");
            var weights = Functional.Constant(new TensorShape(1, 1, 1, 3), new[] { 0.299f, 0.587f, 0.114f });
            var gray = Functional.ReduceSum(rgb * weights, 3, keepdim: true) * 255f; // (1, 64, 64, 1)
            var logits = Functional.Forward(fer, gray.Permute(new[] { 0, 3, 1, 2 }))[0]; // (1, 8)
            var model = graph.Compile(Functional.Softmax(logits, 1));
            ModelQuantizer.QuantizeWeights(QuantizationType.Float16, ref model);

            Directory.CreateDirectory(Path.GetDirectoryName(OutputPath)!);
            ModelWriter.Save(OutputPath, model);
            AssetDatabase.ImportAsset(OutputPath);
            Debug.Log($"SMILE_MODEL_BUILT: {OutputPath} ({new FileInfo(OutputPath).Length / 1048576f:0.0} MB)");
        }
    }
}
