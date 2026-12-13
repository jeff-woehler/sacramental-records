# Testing Guide

## Overview

The SacramentalRecords solution uses **XUnit**, the modern .NET testing framework recommended by Microsoft, with comprehensive code coverage tracking and CI/CD integration.

### Test Projects

```
src/
├── SacramentalRecords.App.Tests/           # WPF App tests (11 tests)
├── LegacySacramentImport.Tests/            # Legacy import tests (13 tests)
└── SacramentalRecords.Infrastructure.Tests/# Infrastructure tests (14 tests)
```

**Total: 38 sample tests, all passing**

## Running Tests

### Quick Start

**PowerShell:**
```powershell
cd D:\dev\sacramental-records
./scripts/run-tests.ps1                    # All tests with coverage
./scripts/run-tests.ps1 -Project App       # App tests only
./scripts/run-tests.ps1 -Project Legacy    # Legacy tests only
```

**Batch:**
```batch
cd D:\dev\sacramental-records
scripts\run-tests.bat                      # All tests with coverage
scripts\run-tests.bat app                  # App tests only
scripts\run-tests.bat legacy               # Legacy tests only
```

**Direct CLI:**
```bash
dotnet test                                # Run all tests
dotnet test --configuration Release        # Release build
dotnet test --verbosity detailed           # Detailed output
```

### Script Options

**PowerShell Parameters:**
```powershell
-Project <All|App|Legacy|Infrastructure>  # Which tests to run (default: All)
-Coverage <$true|$false>                   # Generate coverage report (default: $true)
-Configuration <Debug|Release>             # Build config (default: Debug)
-Verbosity <quiet|minimal|normal|detailed|diagnostic>  # Output level (default: normal)
```

**Examples:**
```powershell
# Run all tests with coverage
./scripts/run-tests.ps1

# Run only App tests with detailed output
./scripts/run-tests.ps1 -Project App -Verbosity detailed

# Run Legacy tests in Release mode without coverage
./scripts/run-tests.ps1 -Project Legacy -Configuration Release -Coverage $false

# Run Infrastructure tests with diagnostic output
./scripts/run-tests.ps1 -Project Infrastructure -Verbosity diagnostic
```

**Batch Arguments:**
```batch
Arg 1: all|app|legacy|infra              # Project filter (default: all)
Arg 2: debug|release                      # Build configuration (default: debug)
Arg 3: nocov                              # Skip coverage (default: collect)
```

**Examples:**
```batch
# Run all tests (batch)
scripts\run-tests.bat

# Run App tests only
scripts\run-tests.bat app

# Run Legacy tests in Release mode without coverage
scripts\run-tests.bat legacy release nocov

# Run Infrastructure tests
scripts\run-tests.bat infra
```

## Test Results & Reports

After running tests, results are saved to `test-results/`:

```
test-results/
├── test-run-20241213-064839.log           # Detailed test output
├── *.trx                                  # TRX format results (CI/CD)
└── coverage/
    └── coverage.opencover.xml             # OpenCover format
```

**Note:** The `test-results/` folder is ignored by git.

### Viewing Coverage

Coverage reports are in OpenCover XML format, compatible with:
- **Visual Studio Code**: Coverage Gutters extension
- **Azure DevOps**: Built-in coverage integration
- **SonarQube**: Code quality analysis
- **ReportGenerator**: HTML report generation

## Visual Studio Integration

Tests automatically appear in Visual Studio:

1. **Test Explorer** → View → Test Explorer (Ctrl+E, T)
2. All test projects auto-discovered
3. Run/Debug individual tests
4. View coverage reports
5. Filter by test name, outcome, or duration

## Test Structure & Best Practices

### Unit Test Anatomy

```csharp
namespace SacramentalRecords.App.Tests;

public class AppIntegrationTests
{
    // Setup test data
    [Fact]
    public void SacramentalRecordsAssembly_IsAccessible()
    {
        var personType = typeof(Person);
        personType.Should().NotBeNull();
        personType.Assembly.GetName().Name.Should().Contain("Domain");
    }

    // Theory-based testing
    [Theory]
    [InlineData("Active")]
    [InlineData("Inactive")]
    public void PersonStatus_CanBeSet(string status)
    {
        status.Should().NotBeNullOrEmpty();
    }
}
```

### Naming Conventions

Follow XUnit and AAA pattern:
- **Test Class**: `ComponentName` + `Tests` suffix
- **Test Method**: `MethodUnderTest_Scenario_Expected` outcome
- **Arrange**: Set up test data
- **Act**: Execute the method
- **Assert**: Verify results

**Examples:**
- ✓ `AppIntegrationTests_WithValidAssembly_ReturnsTrue`
- ✓ `PersonStatus_WithActiveValue_IsRecognized`
- ✓ `PartialDate_TypeExists_InDomain`

### Using FluentAssertions

Prefer FluentAssertions over XUnit assertions:

```csharp
// ✓ Good - Fluent, readable
result.Should().Be(42);
person.GivenName.Should().Be("John");
collection.Should().HaveCount(5);
exception.Message.Should().Contain("not found");

// ✓ Also good for complex assertions
person.Should()
    .NotBeNull()
    .And.HaveGivenName("John")
    .And.HaveFamilyName("Smith");

// ✗ Avoid - Less readable
Assert.Equal(42, result);
Assert.Contains("not found", exception.Message);
```

### Using Moq for Mocking

When testing components with dependencies:

```csharp
using Moq;

public class MergeServiceTests
{
    [Fact]
    public void Merge_WithMockedRepository_ReturnsExpectedResult()
    {
        // Arrange
        var mockRepo = new Mock<IRecordRepository>();
        mockRepo
            .Setup(r => r.GetRecordAsync(It.IsAny<Guid>()))
            .ReturnsAsync(CreateTestRecord());
        
        var service = new MergeService(mockRepo.Object);
        
        // Act
        var result = service.Merge(recordId);
        
        // Assert
        result.Should().NotBeNull();
        mockRepo.Verify(r => r.GetRecordAsync(recordId), Times.Once);
    }
}
```

## Continuous Integration

### GitHub Actions Example

```yaml
- name: Run tests
  run: ./scripts/run-tests.ps1 -Verbosity detailed

- name: Run tests with coverage
  run: dotnet test --configuration Release /p:CollectCoverage=true
```

### Azure Pipelines Example

```yaml
- task: DotNetCoreCLI@2
  inputs:
    command: 'test'
    arguments: '--configuration Release --logger trx --collect:"XPlat Code Coverage"'
```

### Generic CI/CD

```bash
dotnet test --configuration Release --logger:trx --results-directory:./test-results
```

## Coverage Goals

Recommended coverage targets:

| Level   | Coverage | For Projects |
|---------|----------|--------------|
| Minimum | 60%      | Utility code, one-off functions |
| Good    | 75%      | Business logic, core features |
| Excellent | 85%+   | Critical paths, security-sensitive code |

**Note**: Coverage % is a tool, not a goal. Focus on:
- Testing business logic
- Testing error cases
- Testing boundaries & edge cases
- Testing integration points

## Extending Tests

### Adding a New Test File

1. Create file in appropriate test project: `FeatureNameTests.cs`
2. Add using statements:
   ```csharp
   using Xunit;
   using FluentAssertions;
   using Moq; // if needed
   ```
3. Create test class (automatically discovered by XUnit)
4. Add test methods with `[Fact]` or `[Theory]` attributes

### Adding Tests for New Code

Before shipping new code:
1. Write tests for the happy path
2. Write tests for edge cases
3. Write tests for error scenarios
4. Run coverage: `./scripts/run-tests.ps1 -Project <YourProject>`
5. Aim for >75% coverage on the new code

## Troubleshooting

### "dotnet test" not found
- Install .NET 8 SDK: https://dotnet.microsoft.com/download

### Tests not discovered
- Ensure test classes/methods are `public`
- Verify project references are correct in .csproj
- Rebuild solution: `dotnet clean && dotnet build`

### Coverage report not generated
- Check test project has `<IsPackable>false</IsPackable>`
- Verify Coverlet is installed: `dotnet add package coverlet.collector`
- Try: `dotnet test /p:CollectCoverage=true`

### Moq "Setup" not working as expected
- Verify the method/property is virtual or on an interface
- Moq only works with virtual members or interface implementations
- Use `Mock<T>` where T is an interface or class with virtual members

## Dependencies

All test projects include:
- **xunit** (v2.9.3) - Core framework
- **xunit.runner.visualstudio** (v3.1.5) - VS Test Explorer
- **Microsoft.NET.Test.Sdk** (v17.14.1) - Test SDK
- **coverlet.collector** (v6.0.4) - Code coverage
- **FluentAssertions** (v6.12.1) - Readable assertions
- **Moq** (v4.20.70) - Mocking library

## Resources

- **XUnit Documentation**: https://xunit.net/
- **FluentAssertions**: https://fluentassertions.com/
- **Moq**: https://github.com/moq/moq4
- **Coverlet**: https://github.com/coverlet-coverage/coverlet
- **Microsoft Testing Guide**: https://docs.microsoft.com/en-us/dotnet/core/testing/

## Test Projects Overview

### SacramentalRecords.App.Tests

Sample tests demonstrating:
- Domain model integration
- Property validation
- Record type creation
- Fluent assertion patterns

**Files:**
- `AppIntegrationTests.cs` - Domain model instantiation
- `StatusDisplayConverterTests.cs` - Property validation  
- `MergeServiceTests.cs` - Record creation and testing

### LegacySacramentImport.Tests

Sample tests demonstrating:
- Excel file format validation
- Assembly integration
- Domain type interactions

**Files:**
- `ProgramStructureTests.cs` - Assembly integration
- `PdsImportTests.cs` - File format validation
- `MaidenNamesTests.cs` - String handling

### SacramentalRecords.Infrastructure.Tests

Existing comprehensive tests covering:
- Search functionality
- Record filtering
- Name matching

**Files:**
- `SearchTests.cs` - Search and filter operations

## Next Steps

1. **Review Sample Tests** - See examples in each test project
2. **Run Tests Regularly** - Use `./scripts/run-tests.ps1` before each commit
3. **Add More Tests** - Expand based on domain logic
4. **Monitor Coverage** - Maintain >75% on critical code paths
5. **Configure CI/CD** - Integrate with your pipeline
6. **Document Patterns** - Add comments to complex test setups
