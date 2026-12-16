// 인식 모델을 돌릴 곳(GPU Compute · GPU Pixel · CPU). 기본은 GPU Compute(PC에서 검증한 것).
// 폰 성능 측정용(docs/design/android-mobile-port.md 2단계): persistentDataPath/motion-backend.txt에 GPUCompute · GPUPixel · CPU 중 하나를 적으면
// 다음 실행부터 그것을 쓴다(다시 빌드하지 않고 adb로 바꿔 보기). 파일이 없거나 값이 틀리면 기본값.
using System;
using System.IO;
using Unity.InferenceEngine;
using UnityEngine;

namespace Noddsay.Motion
{
    public static class MotionBackend
    {
        static BackendType? s_Current;
        public static BackendType Current => s_Current ??= Resolve();

        static BackendType Resolve()
        {
            try
            {
                var path = Path.Combine(Application.persistentDataPath, "motion-backend.txt");
                if (File.Exists(path) && Enum.TryParse(File.ReadAllText(path).Trim(), true, out BackendType chosen)) return chosen;
            }
            catch (Exception) { }
            return BackendType.GPUCompute;
        }
    }
}
