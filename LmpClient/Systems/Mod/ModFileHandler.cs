using LmpClient.Base;
using LmpClient.Utilities;
using LmpClient.Windows.Mod;
using LmpCommon.ModFile;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LmpClient.Systems.Mod
{
    public class ModFileHandler : SubSystem<ModSystem>
    {
        private static readonly StringBuilder Sb = new StringBuilder();

        // PiMP (pimp.36): hashes of the listed files that are not DLLs, as they were when first asked for. Kept until KSP
        // closes: KSP reads its settings files once, at the start, so a file that is put right now counts after a restart.
        private static readonly Dictionary<string, string> ListedFileHashes = new Dictionary<string, string>();

        public bool ParseModFile(ModControlStructure modFileData)
        {
            if (!ModSystem.Singleton.ModControl)
                return true;

            System.ModControlData = modFileData;
            Sb.Length = 0;

            SaveCurrentModConfigurationFile();

            SetAllPathsToLowercase(modFileData);
            if (!CheckFilesAndExpansions(modFileData))
            {
                LunaLog.LogError("[LMP]: Mod check failed!");
                LunaLog.LogError(Sb.ToString());
                ModWindow.Singleton.Display = true;
                return false;
            }

            System.AllowedParts = modFileData.AllowedParts;
            System.AllowedResources = modFileData.AllowedResources;
            LunaLog.Log("[LMP]: Mod check passed!");
            return true;
        }

        #region Check mod files


        private static void SetAllPathsToLowercase(ModControlStructure modFileInfo)
        {
            modFileInfo.MandatoryPlugins.ForEach(m => m.FilePath = m.FilePath.ToLower());
            modFileInfo.OptionalPlugins.ForEach(m => m.FilePath = m.FilePath.ToLower());
            modFileInfo.ForbiddenPlugins.ForEach(m => m.FilePath = m.FilePath.ToLower());
        }

        private static void SaveCurrentModConfigurationFile()
        {
            var tempModFilePath = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData", "LunaMultiplayer", "Data", "LMPModControl.xml");
            LunaXmlSerializer.WriteToXmlFile(System.ModControlData, tempModFilePath);
        }

        private static bool CheckFilesAndExpansions(ModControlStructure modInfo)
        {
            var checkOk = true;

            var currentExpansions = System.GetInstalledExpansions();
            var missingExpansions = modInfo.RequiredExpansions.Except(currentExpansions).ToArray();
            if (missingExpansions.Any())
            {
                Sb.AppendLine($"Missing {string.Join(", ", missingExpansions)} expansion/s!");
                System.MissingExpansions.AddRange(missingExpansions);
                checkOk = false;
            }

            foreach (var file in System.DllList)
            {
                checkOk &= CheckExistingFile(modInfo, file);
            }

            foreach (var requiredEntry in modInfo.MandatoryPlugins)
            {
                checkOk &= CheckMandatoryFile(requiredEntry);
            }

            foreach (var requiredEntry in modInfo.MandatoryParts)
            {
                checkOk &= CheckMandatoryPart(requiredEntry);
            }

            return checkOk;
        }

        private static bool CheckExistingFile(ModControlStructure modInfo, KeyValuePair<string, string> file)
        {
            var forbiddenItem = modInfo.ForbiddenPlugins.FirstOrDefault(f => f.FilePath == file.Key);
            if (forbiddenItem != null)
            {
                Sb.AppendLine($"Banned file {file.Key} exists on client!");
                System.ForbiddenFilesFound.Add(forbiddenItem);
                return false;
            }

            if (!modInfo.AllowNonListedPlugins && modInfo.MandatoryPlugins.All(f => f.FilePath != file.Key) && modInfo.OptionalPlugins.All(f => f.FilePath != file.Key))
            {
                Sb.AppendLine($"Server does not allow external plugins and file {file.Key} is neither optional nor mandatory!");
                System.NonListedFilesFound.Add(file.Key);
                return false;
            }

            return true;
        }

        /// <summary>Null when this game does not have the file.</summary>
        private static string GetFileHash(string path)
        {
            if (System.DllList.TryGetValue(path, out var sha) || ListedFile.IsPlugin(path)) return sha;

            if (!ListedFileHashes.TryGetValue(path, out sha))
                ListedFileHashes[path] = sha = ListedFile.Sha(CommonUtil.CombinePaths(MainSystem.KspPath, "GameData"), path);
            return sha;
        }

        private static bool CheckMandatoryFile(DllFile item)
        {
            var sha = GetFileHash(item.FilePath);
            if (sha == null)
            {
                Sb.AppendLine($"Required file {item.FilePath} is missing!");
                System.MandatoryFilesNotFound.Add(item);

                return false;
            }
            if (!string.IsNullOrEmpty(item.Sha) && sha != item.Sha)
            {
                Sb.AppendLine($"Required file {item.FilePath} does not match hash {item.Sha}!");
                System.MandatoryFilesDifferentSha.Add(item);

                return false;
            }

            return true;
        }

        private static bool CheckMandatoryPart(MandatoryPart requiredPart)
        {
            var partExists = PartLoader.LoadedPartsList.Any(p => p.name == requiredPart.PartName);
            if (!partExists)
            {
                Sb.AppendLine($"Required part {requiredPart.PartName} is missing!");
                System.MandatoryPartsNotFound.Add(requiredPart);

                return false;
            }

            return true;
        }

        #endregion
    }
}
