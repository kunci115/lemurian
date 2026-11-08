// Listening nodes are drawn from the server's node list: one cluster per node, except the Cold Hearth (the ash zone
// draws its own stone bowl and ember). These pin the placement and the one-art-per-coordinate rule.
using System.Collections.Generic;
using Lemurian.Net;
using NUnit.Framework;
using UnityEngine;

namespace Lemurian.Tests
{
    public class VeinNodeTests
    {
        [Test]
        public void BuildAllDrawsEachNodeOnceAndSkipsTheHearth()
        {
            var root = new GameObject("vein-test").transform;
            var nodes = new List<NodeInfo>
            {
                new NodeInfo { Id = 1, Name = "Weeping Core", X = 60f, Y = 43f },
                new NodeInfo { Id = 2, Name = "Cold Hearth", X = 54f, Y = 42f },
                new NodeInfo { Id = 3, Name = "Gate Keystone", X = 0f, Y = 8f },
            };
            Transform built = null;
            try
            {
                VeinNode.BuildAll(root, nodes, ref built);
                Assert.IsNotNull(built, "the node root is built under the zone");
                Assert.AreEqual(2, built.childCount, "Cold Hearth keeps its own bowl, so only two clusters are drawn");
                var weeping = built.GetChild(0);
                Assert.AreEqual(60f, weeping.localPosition.x, 0.01f);
                Assert.AreEqual(43f, weeping.localPosition.z, 0.01f);
                StringAssert.Contains("Weeping Core", weeping.name);
                var keystone = built.GetChild(1);
                Assert.AreEqual(0f, keystone.localPosition.x, 0.01f);
                Assert.AreEqual(8f, keystone.localPosition.z, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
            }
        }

        [Test]
        public void TwoNodesWithTheSameIdStillKeepTheirOwnCoordinates()
        {
            // Defensive: ids are unique today, but a layout seed must never move a node off its server position.
            var root = new GameObject("vein-test-2").transform;
            var nodes = new List<NodeInfo>
            {
                new NodeInfo { Id = 7, Name = "Fractured Conduit", X = 52f, Y = 43f },
                new NodeInfo { Id = 7, Name = "Crater Vent", X = 58f, Y = 36f },
            };
            Transform built = null;
            try
            {
                VeinNode.BuildAll(root, nodes, ref built);
                Assert.AreEqual(2, built.childCount);
                Assert.AreEqual(52f, built.GetChild(0).localPosition.x, 0.01f);
                Assert.AreEqual(58f, built.GetChild(1).localPosition.x, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(root.gameObject);
            }
        }
    }
}
