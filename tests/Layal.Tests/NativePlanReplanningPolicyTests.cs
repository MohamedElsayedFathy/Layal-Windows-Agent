using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class NativePlanReplanningPolicyTests
{
    [TestMethod]
    public void AllowsOneReplanAfterReadOnlyFailureBeforeAnySideEffect()
    {
        Assert.IsTrue(NativePlanReplanningPolicy.CanReplanAfterFailure(
            "read_text_file", completedSideEffects: 0, previousReplanAttempts: 0, localPlannerAvailable: true));
        Assert.IsTrue(NativePlanReplanningPolicy.CanReplanAfterFailure(
            "web_search", completedSideEffects: 0, previousReplanAttempts: 0, localPlannerAvailable: true));
    }

    [TestMethod]
    public void RejectsReplanningAfterAnyCompletedSideEffect()
    {
        Assert.IsFalse(NativePlanReplanningPolicy.CanReplanAfterFailure(
            "read_text_file", completedSideEffects: 1, previousReplanAttempts: 0, localPlannerAvailable: true));
    }

    [TestMethod]
    public void RejectsReplanningWhenFailedToolCanHaveSideEffects()
    {
        foreach (var tool in new[]
        {
            "create_text_file", "save_memory", "open_url", "launch_allowed_program",
            "browser_click", "browser_upload_file", "call_app_api", "call_mcp_tool",
            "run_dotnet_build", "run_dotnet_test"
        })
        {
            Assert.IsFalse(NativePlanReplanningPolicy.CanReplanAfterFailure(
                tool, completedSideEffects: 0, previousReplanAttempts: 0, localPlannerAvailable: true), tool);
        }
    }

    [TestMethod]
    public void RejectsReplanningWithoutCallbackOrAfterMaximumAttempt()
    {
        Assert.IsFalse(NativePlanReplanningPolicy.CanReplanAfterFailure(
            "read_text_file", completedSideEffects: 0, previousReplanAttempts: 0, localPlannerAvailable: false));
        Assert.IsFalse(NativePlanReplanningPolicy.CanReplanAfterFailure(
            "read_text_file", completedSideEffects: 0,
            previousReplanAttempts: NativePlanReplanningPolicy.MaximumReplanAttempts,
            localPlannerAvailable: true));
    }

    [TestMethod]
    public void UnknownAndEmptyToolsAreNotReadOnly()
    {
        Assert.IsFalse(NativePlanReplanningPolicy.IsReadOnlyTool(null));
        Assert.IsFalse(NativePlanReplanningPolicy.IsReadOnlyTool(string.Empty));
        Assert.IsFalse(NativePlanReplanningPolicy.IsReadOnlyTool("unknown_tool"));
    }
}
