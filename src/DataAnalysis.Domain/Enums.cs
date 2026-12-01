namespace DataAnalysis.Domain;

public enum UserRole
{
    User = 0,
    Admin = 1
}

public enum DatasetFileType
{
    Csv = 0,
    Excel = 1
}

public enum AnalysisStatus
{
    Pending = 0,
    Running = 1,
    Completed = 2,
    Failed = 3
}

/// <summary>
/// Each type maps to one JSON blob returned by the Python analysis module.
/// Adding a new type later needs no schema change (JSON is stored as-is).
/// </summary>
public enum AnalysisResultType
{
    Overview = 0,            // total records, missing values, duplicates
    StatisticalSummary = 1,
    Correlation = 2,
    Distribution = 3,
    Charts = 4
}
