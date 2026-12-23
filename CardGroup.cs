using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MastercardHost
{
    /// <summary>
    /// A card scheme / kernel family. Each card group owns its own Config,
    /// CAPK and Revocation_CAPK directories below the application base directory.
    /// </summary>
    public sealed class CardGroup
    {
        public CardGroup(string id, string displayName, string relativeRoot,
            string capkFileName, string revocationFileName, string defaultConfigName,
            string[] capkRids)
        {
            if (string.IsNullOrEmpty(id))
            {
                throw new ArgumentException("Card group id must not be empty.", nameof(id));
            }
            if (string.IsNullOrEmpty(displayName))
            {
                throw new ArgumentException("Card group display name must not be empty.", nameof(displayName));
            }
            if (string.IsNullOrEmpty(relativeRoot))
            {
                throw new ArgumentException("Card group root directory must not be empty.", nameof(relativeRoot));
            }
            if (capkRids == null || capkRids.Length == 0)
            {
                throw new ArgumentException("Card group must define CAPK batch RIDs.", nameof(capkRids));
            }

            Id = id;
            DisplayName = displayName;
            RelativeRoot = relativeRoot;
            CapkFileName = capkFileName;
            RevocationFileName = revocationFileName;
            DefaultConfigName = defaultConfigName;
            CapkRids = (string[])capkRids.Clone();
        }

        public string Id { get; }

        public string DisplayName { get; }

        public string RelativeRoot { get; }

        public string CapkFileName { get; }

        public string RevocationFileName { get; }

        public string DefaultConfigName { get; }

        /// <summary>RID order used by the existing two-batch CAPK download protocol.</summary>
        public string[] CapkRids { get; }

        public string RootDirectory
        {
            get { return Path.Combine(AppDomain.CurrentDomain.SetupInformation.ApplicationBase, RelativeRoot); }
        }

        public string ConfigDirectory
        {
            get { return Path.Combine(RootDirectory, "Config"); }
        }

        public string CapkDirectory
        {
            get { return Path.Combine(RootDirectory, "CAPK"); }
        }

        public string RevocationDirectory
        {
            get { return Path.Combine(RootDirectory, "Revocation_CAPK"); }
        }

        public string CapkFilePath
        {
            get { return Path.Combine(CapkDirectory, CapkFileName); }
        }

        public string RevocationFilePath
        {
            get { return Path.Combine(RevocationDirectory, RevocationFileName); }
        }

        public string GetConfigFilePath(string configName)
        {
            return Path.Combine(ConfigDirectory, configName + ".json");
        }

        /// <summary>
        /// Resolves a CONF_NAME value to a config file in this card group.
        /// Exact file name wins. As a convenience, spaces/underscores/hyphens and
        /// letter case are ignored when matching (for example "CONFIG 001" and
        /// "CONFIG_001" both resolve to CONFIG 001.json).
        /// </summary>
        public bool TryResolveConfigPath(string requestedName, out string configFilePath)
        {
            configFilePath = null;
            if (string.IsNullOrWhiteSpace(requestedName))
            {
                return false;
            }

            string name = requestedName.Trim();
            if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 5);
            }

            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return false;
            }

            string exactPath = GetConfigFilePath(name);
            if (File.Exists(exactPath))
            {
                configFilePath = exactPath;
                return true;
            }

            if (!Directory.Exists(ConfigDirectory))
            {
                return false;
            }

            string normalized = NormalizeConfigName(name);
            foreach (string file in Directory.GetFiles(ConfigDirectory, "*.json"))
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                if (string.Equals(NormalizeConfigName(fileName), normalized, StringComparison.Ordinal))
                {
                    configFilePath = file;
                    return true;
                }
            }

            return false;
        }

        public string[] GetConfigNames()
        {
            return GetJsonBaseNames(ConfigDirectory);
        }

        public string[] GetCapkFileNames()
        {
            return GetJsonFileNames(CapkDirectory);
        }

        public string[] GetRevocationFileNames()
        {
            return GetJsonFileNames(RevocationDirectory);
        }

        public override string ToString()
        {
            return DisplayName;
        }

        private static string NormalizeConfigName(string name)
        {
            return new string((name ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        }

        private static string[] GetJsonBaseNames(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return new string[0];
            }
            return Directory.GetFiles(directory, "*.json")
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static string[] GetJsonFileNames(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return new string[0];
            }
            return Directory.GetFiles(directory, "*.json")
                .Select(Path.GetFileName)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    /// <summary>
    /// Registry of the card groups exposed in the UI.
    /// The Mastercard group keeps the historical Config\Config, Config\CAPK and
    /// Config\Revocation_CAPK layout. The PURE group lives below Config\PURE.
    /// </summary>
    public static class CardGroupCatalog
    {
        public const string MastercardId = "mastercard";
        public const string PureId = "pure";

        public static readonly CardGroup Mastercard = new CardGroup(
            MastercardId,
            "Mastercard",
            "Config",
            "PAYPASS_CAPK.json",
            "PAYPASS_Revokey.json",
            "PPS_SPI",
            new[] { "A000000004", "B012345678" });

        public static readonly CardGroup Pure = new CardGroup(
            PureId,
            "PURE",
            Path.Combine("Config", "PURE"),
            "PURE_CAPK.json",
            "PURE_Revokey.json",
            "CONFIG 001",
            new[] { "D999999999", "D666666666" });

        public static readonly CardGroup[] All = new[] { Mastercard, Pure };

        public static CardGroup FindById(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }
            foreach (CardGroup group in All)
            {
                if (string.Equals(group.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return group;
                }
            }
            return null;
        }
    }
}
