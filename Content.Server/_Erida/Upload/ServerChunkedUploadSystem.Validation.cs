// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Content.Shared._Erida.Upload;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._Erida.Upload;

public sealed partial class ServerChunkedUploadSystem
{
    private static readonly char[] DisallowedProtoIdChars = [' ', '.'];
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private bool TryApplyPrototypeBatch(List<ChunkedUploadFile> files, out string error)
    {
        var yamlEntries = new List<(string FileName, string Content)>(files.Count);
        List<DryPrototypeEntry> dryEntries = [];
        Dictionary<(Type Kind, string Id), DryPrototypeEntry> batchMap = [];
        HashSet<(string Type, string Id)> batchIds = [];
        HashSet<string> allBatchIds = [];

        // Stage 1: Dry YAML syntax, inheritance & serialization validation BEFORE mutating PrototypeManager.
        foreach (var file in files)
        {
            var fileName = file.RelativePath.CanonPath;
            string yaml;
            try
            {
                yaml = StrictUtf8.GetString(file.Data);
            }
            catch (Exception e)
            {
                error = $"{fileName}: invalid UTF-8 ({e.Message})";
                return false;
            }

            if (yaml.Length > 0 && yaml[0] == '\uFEFF')
                yaml = yaml[1..];

            if (!TryDryParseYaml(fileName, yaml, dryEntries, batchMap, batchIds, allBatchIds, out error))
                return false;

            yamlEntries.Add((fileName, yaml));
        }

        if (!TryDryValidateEntries(dryEntries, batchMap, allBatchIds, out var hasDeferredCrossRef, out error))
            return false;

        var overwritesExisting = false;
        foreach (var entry in dryEntries)
        {
            if (_prototypeManager.TryGetMapping(entry.Kind, entry.Id, out _))
            {
                overwritesExisting = true;
                break;
            }
        }

        // Stage 2: Atomic load + single ReloadPrototypes.
        Dictionary<Type, HashSet<string>> changed = [];
        List<string> loadedYamls = [];
        var currentFile = string.Empty;

        try
        {
            foreach (var (fileName, yaml) in yamlEntries)
            {
                currentFile = fileName;
                _prototypeManager.LoadString(yaml, overwrite: true, changed: changed);
                loadedYamls.Add(yaml);
            }

            currentFile = "ReloadPrototypes";
            _prototypeManager.ReloadPrototypes(changed);

            if (_validatePrototypes && hasDeferredCrossRef && !TryValidateLoadedPrototypes(changed, out error))
            {
                RollbackFailedBatch(loadedYamls, overwritesExisting);
                return false;
            }
        }
        catch (Exception e)
        {
            RollbackFailedBatch(loadedYamls, overwritesExisting);
            error = $"{currentFile}: {e.Message}";
            return false;
        }

        foreach (var (_, yaml) in yamlEntries)
        {
            _loadedPrototypeSources.Add(yaml);
        }

        _loc.ReloadLocalizations();
        error = string.Empty;
        return true;
    }

    private bool TryDryParseYaml(
        string fileName,
        string yaml,
        List<DryPrototypeEntry> dryEntries,
        Dictionary<(Type Kind, string Id), DryPrototypeEntry> batchMap,
        HashSet<(string Type, string Id)> batchIds,
        HashSet<string> allBatchIds,
        out string error)
    {
        try
        {
            var hadAnyDocument = false;
            using var reader = new StringReader(yaml);
            foreach (var doc in DataNodeParser.ParseYamlStream(reader))
            {
                hadAnyDocument = true;
                if (doc.Root is not SequenceDataNode seq)
                {
                    error = $"{fileName}: YAML root must be a sequence of prototype mappings.";
                    return false;
                }

                foreach (var entry in seq.Sequence)
                {
                    if (entry is not MappingDataNode mapping)
                    {
                        error = $"{fileName}: prototype entry must be a YAML mapping.";
                        return false;
                    }

                    if (!mapping.TryGet<ValueDataNode>("type", out var typeNode)
                        || string.IsNullOrWhiteSpace(typeNode.Value))
                    {
                        error = $"{fileName}: prototype entry is missing a valid 'type' field.";
                        return false;
                    }

                    if (!mapping.TryGet<ValueDataNode>("id", out var idNode)
                        || string.IsNullOrWhiteSpace(idNode.Value))
                    {
                        error = $"{fileName}: prototype of type '{typeNode.Value}' is missing a valid 'id' field.";
                        return false;
                    }

                    foreach (var badChar in DisallowedProtoIdChars)
                    {
                        if (idNode.Value.Contains(badChar))
                        {
                            error = $"{fileName}: prototype id '{idNode.Value}' contains disallowed character '{badChar}'.";
                            return false;
                        }
                    }

                    if (!batchIds.Add((typeNode.Value, idNode.Value)))
                    {
                        error = $"{fileName}: duplicate prototype '{typeNode.Value}' with id '{idNode.Value}' in batch.";
                        return false;
                    }

                    allBatchIds.Add(idNode.Value);

                    if (!_prototypeManager.TryGetKindType(typeNode.Value, out var kind))
                    {
                        if (_prototypeManager.IsIgnored(typeNode.Value))
                            continue;

                        error = $"{fileName}: unknown prototype type '{typeNode.Value}'.";
                        return false;
                    }

                    var dryEntry = new DryPrototypeEntry(fileName, kind, idNode.Value, mapping);
                    dryEntries.Add(dryEntry);
                    batchMap[(kind, idNode.Value)] = dryEntry;
                }
            }

            if (!hadAnyDocument)
            {
                error = $"{fileName}: YAML file is empty.";
                return false;
            }
        }
        catch (Exception e)
        {
            error = $"{fileName}: YAML parse error ({e.Message})";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private bool TryDryValidateEntries(
        List<DryPrototypeEntry> dryEntries,
        Dictionary<(Type Kind, string Id), DryPrototypeEntry> batchMap,
        HashSet<string> allBatchIds,
        out bool hasDeferredCrossRef,
        out string error)
    {
        hasDeferredCrossRef = false;

        foreach (var entry in dryEntries)
        {
            if (!TryResolveComposedMapping(entry, batchMap, out error))
                return false;
        }

        if (!_validatePrototypes)
        {
            error = string.Empty;
            return true;
        }

        foreach (var entry in dryEntries)
        {
            var composed = entry.ComposedMapping!;
            var isAbstract = false;

            if (composed.TryGet(AbstractDataFieldAttribute.Name, out var absNode))
            {
                if (absNode is not ValueDataNode absVal || !bool.TryParse(absVal.Value, out isAbstract))
                {
                    error = $"{entry.FileName}: invalid '{AbstractDataFieldAttribute.Name}' field in {entry.Kind.Name}({entry.Id}).";
                    return false;
                }
            }

            var validationMapping = composed.Copy();
            if (entry.Kind.IsAssignableTo(typeof(IInheritingPrototype)))
                validationMapping.Remove(ParentDataFieldAttribute.Name);

            List<ErrorNode> hardErrors = [];
            foreach (var err in _serializationManager.ValidateNode(entry.Kind, validationMapping).GetErrors())
            {
                if (!err.AlwaysRelevant)
                    continue;

                if (err.Node is ValueDataNode valNode && allBatchIds.Contains(valNode.Value))
                {
                    hasDeferredCrossRef = true;
                    continue;
                }

                hardErrors.Add(err);
            }

            if (hardErrors.Count > 0)
            {
                var details = string.Join("; ", hardErrors.Select(x => x.ErrorReason));
                error = $"Validation failed for {entry.Kind.Name}({entry.Id}): {details}";
                return false;
            }

            if (isAbstract)
                continue;

            try
            {
                if (_serializationManager.Read(entry.Kind, validationMapping) == null)
                {
                    error = $"Failed to instantiate prototype {entry.Kind.Name}({entry.Id}).";
                    return false;
                }
            }
            catch (Exception e)
            {
                error = $"Failed to instantiate prototype {entry.Kind.Name}({entry.Id}): {e.Message}";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private bool TryResolveComposedMapping(
        DryPrototypeEntry entry,
        Dictionary<(Type Kind, string Id), DryPrototypeEntry> batchMap,
        out string error)
    {
        if (entry.State == ResolveState.Visited)
        {
            error = string.Empty;
            return true;
        }

        if (entry.State == ResolveState.Visiting)
        {
            error = $"{entry.FileName}: circular parent inheritance detected for {entry.Kind.Name}({entry.Id}).";
            return false;
        }

        entry.State = ResolveState.Visiting;

        var mapping = entry.RawMapping.Copy();
        mapping.Remove("type");

        if (entry.Kind.IsAssignableTo(typeof(IInheritingPrototype))
            && mapping.TryGet(ParentDataFieldAttribute.Name, out var parentNode))
        {
            if (!TryExtractParentIds(entry, parentNode, out var parentIds, out error))
                return false;

            if (parentIds.Length > 0)
            {
                var parentMappings = new MappingDataNode[parentIds.Length];
                for (var i = 0; i < parentIds.Length; i++)
                {
                    var parentId = parentIds[i];
                    if (batchMap.TryGetValue((entry.Kind, parentId), out var batchParent))
                    {
                        if (!TryResolveComposedMapping(batchParent, batchMap, out error))
                            return false;

                        parentMappings[i] = batchParent.ComposedMapping!;
                    }
                    else if (_prototypeManager.TryGetMapping(entry.Kind, parentId, out var existingParent))
                    {
                        parentMappings[i] = existingParent;
                    }
                    else
                    {
                        error = $"{entry.FileName}: prototype {entry.Kind.Name}({entry.Id}) references unknown parent '{parentId}'.";
                        return false;
                    }
                }

                try
                {
                    mapping = parentMappings.Length == 1
                        ? _serializationManager.PushCompositionWithGenericNode(entry.Kind, parentMappings[0], mapping)
                        : _serializationManager.PushCompositionWithGenericNode(entry.Kind, parentMappings, mapping);
                }
                catch (Exception e)
                {
                    error = $"{entry.FileName}: failed to resolve inheritance for {entry.Kind.Name}({entry.Id}): {e.Message}";
                    return false;
                }
            }
        }

        entry.ComposedMapping = mapping;
        entry.State = ResolveState.Visited;
        error = string.Empty;
        return true;
    }

    private static bool TryExtractParentIds(
        DryPrototypeEntry entry,
        DataNode parentNode,
        out string[] parentIds,
        out string error)
    {
        switch (parentNode)
        {
            case ValueDataNode valueNode:
                if (string.IsNullOrWhiteSpace(valueNode.Value))
                {
                    parentIds = [];
                    error = $"{entry.FileName}: empty 'parent' field in {entry.Kind.Name}({entry.Id}).";
                    return false;
                }

                parentIds = [valueNode.Value];
                error = string.Empty;
                return true;

            case SequenceDataNode seqNode:
                var ids = new string[seqNode.Count];
                for (var i = 0; i < seqNode.Count; i++)
                {
                    if (seqNode[i] is not ValueDataNode elem || string.IsNullOrWhiteSpace(elem.Value))
                    {
                        parentIds = [];
                        error = $"{entry.FileName}: invalid 'parent' entry in {entry.Kind.Name}({entry.Id}).";
                        return false;
                    }

                    ids[i] = elem.Value;
                }

                parentIds = ids;
                error = string.Empty;
                return true;

            default:
                parentIds = [];
                error = $"{entry.FileName}: invalid 'parent' field in {entry.Kind.Name}({entry.Id}).";
                return false;
        }
    }

    private bool TryValidateLoadedPrototypes(Dictionary<Type, HashSet<string>> changed, out string error)
    {
        foreach (var (kind, ids) in changed)
        {
            foreach (var id in ids)
            {
                if (!_prototypeManager.TryGetMapping(kind, id, out var mapping))
                    continue;

                var isAbstract = mapping.TryGet<ValueDataNode>(AbstractDataFieldAttribute.Name, out var absNode) && absNode.AsBool();
                if (!isAbstract && !_prototypeManager.TryIndex(kind, id, out _))
                {
                    error = $"Failed to instantiate prototype {kind.Name}({id}).";
                    return false;
                }

                var validationMapping = mapping;
                if (mapping.Has("type"))
                {
                    validationMapping = mapping.Copy();
                    validationMapping.Remove("type");
                }

                var errors = _serializationManager.ValidateNode(kind, validationMapping)
                    .GetErrors()
                    .Where(x => x.AlwaysRelevant)
                    .ToArray();

                if (errors.Length > 0)
                {
                    var details = string.Join("; ", errors.Select(x => x.ErrorReason));
                    error = $"Validation failed for {kind.Name}({id}): {details}";
                    return false;
                }
            }
        }

        error = string.Empty;
        return true;
    }

    private void RollbackFailedBatch(List<string> loadedYamls, bool overwritesExisting)
    {
        if (loadedYamls.Count == 0)
            return;

        if (!overwritesExisting)
        {
            try
            {
                foreach (var yaml in loadedYamls)
                {
                    _prototypeManager.RemoveString(yaml);
                }

                return;
            }
            catch (Exception e)
            {
                _sawmill.Error($"Fast rollback failed, falling back to full prototype reset: {e}");
            }
        }

        RollbackPrototypes();
    }

    private void RollbackPrototypes()
    {
        try
        {
            _prototypeManager.Reset();
            if (_loadedPrototypeSources.Count == 0)
                return;

            Dictionary<Type, HashSet<string>> restored = [];
            foreach (var source in _loadedPrototypeSources)
            {
                _prototypeManager.LoadString(source, overwrite: true, changed: restored);
            }

            _prototypeManager.ReloadPrototypes(restored);
            _loc.ReloadLocalizations();
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to rollback prototypes after invalid upload: {e}");
        }
    }

    private enum ResolveState : byte
    {
        Unvisited = 0,
        Visiting = 1,
        Visited = 2,
    }

    private sealed class DryPrototypeEntry(string fileName, Type kind, string id, MappingDataNode rawMapping)
    {
        public readonly string FileName = fileName;
        public readonly Type Kind = kind;
        public readonly string Id = id;
        public readonly MappingDataNode RawMapping = rawMapping;
        public MappingDataNode? ComposedMapping;
        public ResolveState State;
    }
}
