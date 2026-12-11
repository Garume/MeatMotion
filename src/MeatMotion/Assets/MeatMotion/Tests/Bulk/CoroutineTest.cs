using System.Collections;
using UnityEngine.TestTools;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class CoroutineTest
    {
        [UnityTest]
        public IEnumerator Test_ToYieldInteraction()
        {
            yield return LMotion.Create(0f, 10f, 3f)
                .BindToUnityLogger()
                .ToYieldInstruction();
        }
    }
}