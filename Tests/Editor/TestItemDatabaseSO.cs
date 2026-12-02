using System.Collections.Generic;
using UnityEngine;

namespace Haru.DataSheets.Tests
{
    public sealed class TestItemDatabaseSO : ScriptableObject
    {
        public List<TestItemSO> items = new List<TestItemSO>();
    }
}
