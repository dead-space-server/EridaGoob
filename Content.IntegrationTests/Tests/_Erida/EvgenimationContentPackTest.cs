// SPDX-FileCopyrightText: 2026 Kiwuru / Kitty <olosa15f@gmail.com>
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Tests;
using Content.Shared.VendingMachines;
using Robust.UnitTesting;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._Erida;

[TestFixture]
public sealed class EvgenimationContentPackTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task PackPrototypesLoadAndSerialize(bool client)
    {
        await using var pair = await PoolManager.GetServerClient();
        RobustIntegrationTest.IntegrationInstance instance = client ? pair.Client : pair.Server;
        await instance.WaitAssertion(() =>
        {
            var resources = instance.ResolveDependency<IResourceManager>();
            var prototypes = instance.ResolveDependency<IPrototypeManager>();
            var files = resources.ContentFindFiles("/Prototypes/_Erida/ContentPacks/Evgenimation")
                .Where(path => path.ToString().EndsWith(".yml", StringComparison.Ordinal)).ToArray();
            Assert.That(files, Is.Not.Empty);
            var declared = new HashSet<(Type Kind, string Id)>();
            foreach (var file in files)
            {
                using var reader = resources.ContentFileReadText(file);
                var yaml = new YamlStream();
                yaml.Load(reader);
                foreach (var node in ((YamlSequenceNode) yaml.Documents[0].RootNode).Children)
                {
                    var mapping = (YamlMappingNode) node;
                    var kind = ((YamlScalarNode) mapping.Children[new YamlScalarNode("type")]).Value!;
                    var id = ((YamlScalarNode) mapping.Children[new YamlScalarNode("id")]).Value!;
                    var key = (prototypes.GetKindType(kind), id);
                    Assert.That(declared.Add(key), Is.True, $"Duplicate declaration {kind}/{id}");
                    Assert.That(prototypes.TryGetMapping(key.Item1, id, out _), Is.True,
                        $"Failed to load mapping {kind}/{id} from {file}");
                    var isAbstract = mapping.Children.TryGetValue(new YamlScalarNode("abstract"), out var abstractNode)
                        && ((YamlScalarNode) abstractNode).Value == "true";
                    if (!isAbstract)
                        Assert.That(prototypes.TryIndex(key.Item1, id, out _), Is.True,
                            $"Failed to load {kind}/{id} from {file}");
                }
            }
            var inventory = prototypes.Index<VendingMachineInventoryPrototype>("ClothesMateInventory");
            var packProducts = inventory.StartingInventory.Keys
                .Where(id => id.Id.StartsWith("EridaEL", StringComparison.Ordinal)).ToArray();
            Assert.That(packProducts, Is.Not.Empty, "The ordinary ClothesMate must stock the clothing pack");
            foreach (var product in packProducts)
                Assert.That(prototypes.TryIndex(product, out _), Is.True, $"Unknown ClothesMate product {product}");
            declared.Add((typeof(VendingMachineInventoryPrototype), "ClothesMateInventory"));
            var serialization = instance.ResolveDependency<ISerializationManager>();
            var context = new PrototypeSaveTest.TestEntityUidContext(serialization);
            var errors = new List<string>();
            foreach (var (kind, id) in declared)
            {
                if (!prototypes.TryIndex(kind, id, out var prototype))
                    continue; // Abstract prototypes only have mappings.
                var node = serialization.WriteValue(kind, prototype, alwaysWrite: true, context: context);
                errors.AddRange(serialization.ValidateNode(kind, node, context: context).GetErrors()
                    .Select(error => $"{id}: {error.ErrorReason}"));
            }
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        });
        await pair.CleanReturnAsync();
    }
}
