// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Content.Shared._Erida.Upload;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._Erida.Upload;

public sealed partial class ServerChunkedUploadSystem
{
    private static readonly char[] DisallowedProtoIdChars = [' ', '.'];
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private bool TryApplyPrototypeBatch(List<ChunkedUploadFile> files, out string error)
    {
        var yamlEntries = new List<(string FileName, string Content)>(files.Count);

        // Stage 1: Dry YAML syntax & basic structure check before mutating PrototypeManager.
        HashSet<(string Type, string Id)> batchIds = [];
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

            if (!TryDryValidateYaml(fileName, yaml, batchIds, out error))
                return false;

            yamlEntries.Add((fileName, yaml));
        }

        // Stage 2: Atomic load + single ReloadPrototypes + full serialization validation with rollback.
        Dictionary<Type, HashSet<string>> changed = [];
        var currentFile = string.Empty;

        try
        {
            foreach (var (fileName, yaml) in yamlEntries)
            {
                currentFile = fileName;
                _prototypeManager.LoadString(yaml, overwrite: true, changed: changed);
            }

            currentFile = "ReloadPrototypes";
            _prototypeManager.ReloadPrototypes(changed);

            if (_validatePrototypes && !TryValidateLoadedPrototypes(changed, out error))
            {
                RollbackPrototypes();
                return false;
            }
        }
        catch (Exception e)
        {
            RollbackPrototypes();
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

    private bool TryDryValidateYaml(
        string fileName,
        string yaml,
        HashSet<(string Type, string Id)> batchIds,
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

    private bool TryValidateLoadedPrototypes(Dictionary<Type, HashSet<string>> changed, out string error)
    {
        foreach (var (kind, ids) in changed)
        {
            foreach (var id in ids)
            {
                if (!_prototypeManager.TryGetMapping(kind, id, out var mapping))
                    continue;

                var isAbstract = mapping.TryGet<ValueDataNode>("abstract", out var absNode) && absNode.AsBool();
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
}
