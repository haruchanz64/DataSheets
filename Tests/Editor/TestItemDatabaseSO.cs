using System.Collections.Generic;
using UnityEngine;

namespace DataSheets.Tests
{
    public sealed class TestItemDatabaseSO : ScriptableObject
    {
        public List<TestItemSO> items = new List<TestItemSO>();
    }
}
