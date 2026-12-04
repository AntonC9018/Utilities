### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AUW0001 | Usage | Error | Wrapper must be a partial readonly record struct with one positional parameter
AUW0002 | Usage | Error | Optional type must be a partial readonly record struct with no conflicting members
AUW0003 | Usage | Error | Null sentinel member must be accessible, static, and match the wrapped value type
AUW0004 | Usage | Error | Wrapper types must be top-level and non-generic
AUW0005 | Usage | Error | Wrapper value types cannot be object or interfaces
