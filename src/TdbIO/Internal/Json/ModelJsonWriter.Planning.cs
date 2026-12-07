using System.Text.Json;

namespace TdbIO.Internal;

internal static partial class ModelJsonWriter
{
    private static void WritePlanning(Utf8JsonWriter writer, TeklaModel model)
    {
        if (model.Tasks.Count == 0 && model.TaskScenarios.Count == 0 &&
            model.TaskDependencies.Count == 0 && model.TaskWorkTypes.Count == 0)
            return;

        writer.WriteStartObject("planning");
        writer.WriteStartArray("tasks");
        foreach (var task in model.Tasks)
            WritePlanningTask(writer, task);
        writer.WriteEndArray();

        if (model.TaskScenarios.Count > 0)
        {
            writer.WriteStartArray("scenarios");
            foreach (var scenario in model.TaskScenarios)
            {
                writer.WriteStartObject();
                writer.WriteNumber("id", scenario.Id);
                if (scenario.Name is { } name) writer.WriteString("name", name);
                writer.WriteStartArray("taskIds");
                foreach (int taskId in scenario.TaskIds)
                    writer.WriteNumberValue(taskId);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        writer.WriteStartArray("dependencies");
        foreach (var dependency in model.TaskDependencies)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", dependency.Id);
            if (dependency.ObjectGuid is Guid guid) writer.WriteString("objectGuid", guid);
            writer.WriteNumber("primaryTaskId", dependency.PrimaryTaskId);
            writer.WriteNumber("secondaryTaskId", dependency.SecondaryTaskId);
            writer.WriteNumber("type", (int)dependency.Type);
            writer.WriteNumber("lagHours", dependency.LagHours);
            writer.WriteBoolean("isLocal", dependency.IsLocal);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteStartArray("workTypes");
        foreach (var type in model.TaskWorkTypes)
        {
            writer.WriteStartObject();
            writer.WriteNumber("id", type.Id);
            if (type.ObjectGuid is Guid guid) writer.WriteString("objectGuid", guid);
            writer.WriteString("name", type.Name);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WritePlanningTask(Utf8JsonWriter writer, Db1Task task)
    {
        writer.WriteStartObject();
        writer.WriteNumber("id", task.Id);
        if (task.ObjectGuid is Guid guid) writer.WriteString("objectGuid", guid);
        writer.WriteString("name", task.Name);
        if (task.ScenarioId is int scenario) writer.WriteNumber("scenarioId", scenario);
        if (task.ScenarioName is { } scenarioName) writer.WriteString("scenarioName", scenarioName);
        if (task.ScenarioNameAttribute is { } scenarioNameAttribute) writer.WriteString("scenarioNameAttribute", scenarioNameAttribute);
        if (task.ScheduleRowIndex is int index) writer.WriteNumber("scheduleRowIndex", index);
        if (task.PlannedStart is { } plannedStart) writer.WriteString("plannedStart", plannedStart);
        if (task.PlannedEnd is { } plannedEnd) writer.WriteString("plannedEnd", plannedEnd);
        if (task.ActualStart is { } actualStart) writer.WriteString("actualStart", actualStart);
        if (task.ActualEnd is { } actualEnd) writer.WriteString("actualEnd", actualEnd);
        if (task.CompletionPercentage is int completion) writer.WriteNumber("completionPercentage", completion);
        if (task.TrackingMode is { } tracking) writer.WriteString("trackingMode", tracking.ToString());
        if (task.LegacyAutomaticCompletion is bool legacy) writer.WriteBoolean("legacyAutomaticCompletion", legacy);
        if (task.HasFixedScheduleEnd is bool fixedEnd) writer.WriteBoolean("hasFixedScheduleEnd", fixedEnd);
        if (task.IsScheduleLocked is bool locked) writer.WriteBoolean("isScheduleLocked", locked);
        if (task.DependencyBehavior is { } behavior) writer.WriteNumber("dependencyBehavior", (int)behavior);
        if (task.IsCritical is bool critical) writer.WriteBoolean("isCritical", critical);
        if (task.IsLocal is bool local) writer.WriteBoolean("isLocal", local);
        if (task.Description is { } description) writer.WriteString("description", description);
        if (task.Url is { } url) writer.WriteString("url", url);
        if (task.ActivityCode is { } activityCode) writer.WriteString("activityCode", activityCode);
        if (task.ExternalIdText is { } externalIdText) writer.WriteString("externalIdText", externalIdText);
        if (task.ExternalIds.Count > 0)
        {
            writer.WriteStartArray("externalIds");
            foreach (var external in task.ExternalIds)
            {
                writer.WriteStartObject();
                writer.WriteString("systemCode", external.SystemCode);
                writer.WriteString("id", external.Id);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
        if (task.WorkTypeCode is { } workTypeCode) writer.WriteString("workTypeCode", workTypeCode);
        if (task.WorkTypeName is { } workTypeName) writer.WriteString("workTypeName", workTypeName);
        if (task.ContractorCode is { } contractorCode) writer.WriteString("contractorCode", contractorCode);
        if (task.ContractorName is { } contractorName) writer.WriteString("contractorName", contractorName);
        if (task.PlannedWorkAmount is double plannedAmount) writer.WriteNumber("plannedWorkAmount", plannedAmount);
        if (task.ActualWorkAmount is double actualAmount) writer.WriteNumber("actualWorkAmount", actualAmount);
        if (task.WorkQuantity is double quantity) writer.WriteNumber("workQuantity", quantity);
        if (task.PlannedProductionRate is double plannedRate) writer.WriteNumber("plannedProductionRate", plannedRate);
        if (task.PlannedWorkDuration is double plannedDuration) writer.WriteNumber("plannedWorkDuration", plannedDuration);
        if (task.ActualProductionRate is double actualRate) writer.WriteNumber("actualProductionRate", actualRate);
        if (task.ActualCompletedWorkload is double actualWorkload) writer.WriteNumber("actualCompletedWorkload", actualWorkload);
        if (task.PlannedPartsWorkHours is double plannedHours) writer.WriteNumber("plannedPartsWorkHours", plannedHours);
        if (task.ActualPartsWorkHours is double actualHours) writer.WriteNumber("actualPartsWorkHours", actualHours);
        if (task.PlannedPartsWorkload is double plannedParts) writer.WriteNumber("plannedPartsWorkload", plannedParts);
        if (task.CompletedPartsWorkload is double completedParts) writer.WriteNumber("completedPartsWorkload", completedParts);

        writer.WriteStartArray("memberIds");
        foreach (int id in task.MemberIds)
            writer.WriteNumberValue(id);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
