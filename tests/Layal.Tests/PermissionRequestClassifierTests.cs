using System.Text.Json.Nodes;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class PermissionRequestClassifierTests
{
    [DataTestMethod]
    [DataRow("list_app_api_connections")]
    [DataRow("get_open_window_titles")]
    [DataRow("inspect_window_controls")]
    [DataRow("browser_read_page")]
    public void LocalOnlyReadActionsAreNotLabelledAsExternalSharing(string toolName)
    {
        var request = PermissionRequestClassifier.Create(
            toolName,
            new JsonObject(),
            keepReadDataLocal: true,
            reason: "Read local data",
            details: "The result remains local.");

        Assert.AreEqual(
            PermissionActionCategory.Read | PermissionActionCategory.LocalProcessing,
            request.Category);
        Assert.IsFalse((request.Category & PermissionActionCategory.ExternalShare) != PermissionActionCategory.None);
    }

    [DataTestMethod]
    [DataRow("list_app_api_connections")]
    [DataRow("get_open_window_titles")]
    [DataRow("inspect_window_controls")]
    [DataRow("browser_read_page")]
    public void ProviderSharingReadActionsRemainExplicitlyClassified(string toolName)
    {
        var request = PermissionRequestClassifier.Create(
            toolName,
            new JsonObject(),
            keepReadDataLocal: false,
            reason: "Read and share data",
            details: "The result is returned to the configured provider.");

        Assert.AreEqual(
            PermissionActionCategory.Read | PermissionActionCategory.ExternalShare,
            request.Category);
        Assert.IsFalse((request.Category & PermissionActionCategory.LocalProcessing) != PermissionActionCategory.None);
    }
}
