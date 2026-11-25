using System.Collections.Generic;
using UnityEngine;

namespace ScriptableDataToolkit.Tests
{
    public sealed class TestItemDatabaseSO : ScriptableObject
    {
        public List<TestItemSO> items = new List<TestItemSO>();
    }
}
