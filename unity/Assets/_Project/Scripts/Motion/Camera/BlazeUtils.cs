// Unity-Technologies/inference-engine-samples BlazeDetectionSample/Pose/Assets/Scripts/BlazeUtils.cs 그대로(Apache-2.0).
using System;
using System.Globalization;
using Unity.Mathematics;
using Unity.InferenceEngine;
using UnityEngine;

public static class BlazeUtils
{
    // matrix utility
    public static float2x3 mul(float2x3 a, float2x3 b)
    {
        return new float2x3(
            a[0][0] * b[0][0] + a[1][0] * b[0][1],
            a[0][0] * b[1][0] + a[1][0] * b[1][1],
            a[0][0] * b[2][0] + a[1][0] * b[2][1] + a[2][0],
            a[0][1] * b[0][0] + a[1][1] * b[0][1],
            a[0][1] * b[1][0] + a[1][1] * b[1][1],
            a[0][1] * b[2][0] + a[1][1] * b[2][1] + a[2][1]
        );
    }

    public static float2 mul(float2x3 a, float2 b)
    {
        return new float2(
            a[0][0] * b.x + a[1][0] * b.y + a[2][0],
            a[0][1] * b.x + a[1][1] * b.y + a[2][1]
        );
    }

    public static float2x3 RotationMatrix(float theta)
    {
        var sinTheta = math.sin(theta);
        var cosTheta = math.cos(theta);
        return new float2x3(
            cosTheta, -sinTheta, 0,
            sinTheta, cosTheta, 0
        );
    }

    public static float2x3 TranslationMatrix(float2 delta)
    {
        return new float2x3(
            1, 0, delta.x,
            0, 1, delta.y
        );
    }

    public static float2x3 ScaleMatrix(float2 scale)
    {
        return new float2x3(
            scale.x, 0, 0,
            0, scale.y, 0
        );
    }

    // model filtering utility
    static FunctionalTensor ScoreFiltering(FunctionalTensor rawScores, float scoreThreshold)
    {
        return Functional.Sigmoid(Functional.Clamp(rawScores, -scoreThreshold, scoreThreshold));
    }

    public static (FunctionalTensor, FunctionalTensor, FunctionalTensor) ArgMaxFiltering(FunctionalTensor rawBoxes, FunctionalTensor rawScores)
    {
        var detectionScores = ScoreFiltering(rawScores, 100f); // (1, 2254, 1)
        var bestScoreIndex = Functional.ArgMax(rawScores, 1).Squeeze();

        var selectedBoxes = Functional.IndexSelect(rawBoxes, 1, bestScoreIndex).Unsqueeze(0); // (1, 1, 16)
        var selectedScores = Functional.IndexSelect(detectionScores, 1, bestScoreIndex).Unsqueeze(0); // (1, 1, 1)

        return (bestScoreIndex, selectedScores, selectedBoxes);
    }

    // image transform utility
    static ComputeShader s_ImageTransformShader = Resources.Load<ComputeShader>("ComputeShaders/ImageTransform");
    static int s_ImageSample = s_ImageTransformShader.FindKernel("ImageSample");
    static int s_Optr = Shader.PropertyToID("Optr");
    static int s_X_tex2D = Shader.PropertyToID("X_tex2D");
    static int s_O_height = Shader.PropertyToID("O_height");
    static int s_O_width = Shader.PropertyToID("O_width");
    static int s_O_channels = Shader.PropertyToID("O_channels");
    static int s_X_height = Shader.PropertyToID("X_height");
    static int s_X_width = Shader.PropertyToID("X_width");
    static int s_affineMatrix = Shader.PropertyToID("affineMatrix");
    static int s_maskRect = Shader.PropertyToID("maskRect");
    static int s_cutRows = Shader.PropertyToID("cutRows");
    static int s_keepX0 = Shader.PropertyToID("keepX0"), s_keepX1 = Shader.PropertyToID("keepX1");

    static int IDivC(int v, int div)
    {
        return (v + div - 1) / div;
    }

    public static void SampleImageAffine(Texture srcTexture, Tensor<float> dstTensor, float2x3 M) => SampleImageAffine(srcTexture, dstTensor, M, new float4(1, 1, 0, 0));

    // mask = 검게 가릴 사각형(원본 그림 픽셀, 아래가 0: x0, y0, x1, y1), x0 > x1이면 가리지 않음
    public static void SampleImageAffine(Texture srcTexture, Tensor<float> dstTensor, float2x3 M, float4 mask) => SampleImageAffine(srcTexture, dstTensor, M, mask, 0);

    // cutRows = 출력 그림의 위 몇 줄을 0으로 지울지(0 = 안 지움)
    public static void SampleImageAffine(Texture srcTexture, Tensor<float> dstTensor, float2x3 M, float4 mask, int cutRows) => SampleImageAffine(srcTexture, dstTensor, M, mask, cutRows, 0, 0);

    // keepX0 < keepX1이면 출력 그림의 그 가로 열만 남기고 밖은 0으로(손 드는 동작 중 바로 뒤 사람의 내린 팔 지우기)
    public static void SampleImageAffine(Texture srcTexture, Tensor<float> dstTensor, float2x3 M, float4 mask, int cutRows, int keepX0, int keepX1)
    {
        var tensorData = ComputeTensorData.Pin(dstTensor, false);

        s_ImageTransformShader.SetTexture(s_ImageSample, s_X_tex2D, srcTexture);
        s_ImageTransformShader.SetBuffer(s_ImageSample, s_Optr, tensorData.buffer);

        s_ImageTransformShader.SetInt(s_O_height, dstTensor.shape[1]);
        s_ImageTransformShader.SetInt(s_O_width, dstTensor.shape[2]);
        s_ImageTransformShader.SetInt(s_O_channels, dstTensor.shape[3]);
        s_ImageTransformShader.SetInt(s_X_height, srcTexture.height);
        s_ImageTransformShader.SetInt(s_X_width, srcTexture.width);

        s_ImageTransformShader.SetVector(s_maskRect, new Vector4(mask.x, mask.y, mask.z, mask.w));
        s_ImageTransformShader.SetInt(s_cutRows, cutRows);
        s_ImageTransformShader.SetInt(s_keepX0, keepX0);
        s_ImageTransformShader.SetInt(s_keepX1, keepX1);
        s_ImageTransformShader.SetMatrix(s_affineMatrix, new Matrix4x4(new Vector4(M[0][0], M[0][1]), new Vector4(M[1][0], M[1][1]), new Vector4(M[2][0], M[2][1]), Vector4.zero));

        s_ImageTransformShader.Dispatch(s_ImageSample, IDivC(dstTensor.shape[1], 8), IDivC(dstTensor.shape[1], 8), 1);
    }

    public static float[,] LoadAnchors(string csv, int numAnchors)
    {
        var anchors = new float[numAnchors, 4];
        var anchorLines = csv.Split('\n');

        for (var i = 0; i < numAnchors; i++)
        {
            var anchorValues = anchorLines[i].Split(',');
            for (var j = 0; j < 4; j++)
            {
                anchors[i, j] = float.Parse(anchorValues[j], CultureInfo.InvariantCulture);
            }
        }

        return anchors;
    }
}
