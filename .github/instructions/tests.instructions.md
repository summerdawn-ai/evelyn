---
description: "Use when writing or changing automated tests."
applyTo: "tests/**/*.cs"
---

# Tests

- DO use xUnit for new and modified tests.
- DO read the existing tests in the same area first, then match the local naming, structure, and test density. If an area is sparse, keep it sparse unless the task clearly calls for broader coverage.
- DO prefer a small, focused set of tests for the changed behavior and the main edge or regression path. Add more cases only when they exercise meaningfully different behavior.
- DO prefer tests that verify behavior and business logic over exact formatting or wording, unless the text itself is the specified behavior.
- DO prefer `[Theory]` with `InlineData`, `MemberData`, or similar parameterized patterns when the same assertion shape repeats across multiple inputs. Use `[Fact]` for one-off scenarios.
- DO add tests to an existing test project when one already covers the area. Do not create a new test project unless explicitly instructed or the surrounding code already has an established test-project pattern.
- DO default to one test class per unit under test, name it after that unit with the `Tests` suffix, and keep it in a correspondingly named file. Use shared support files if needed.
- DO name focused tests `<Method>_<Scenario>_<Outcome>` after the production method actually exercised, preserving meaningful scenario details when renaming.
- DO insert new tests in the correct position alongside existing tests in a test class. Keep related tests together and follow the file's existing order; do not automatically prepend new tests to the top of the file. Use `#region` groups when there are many related tests.

  Example:

  ```csharp
  public sealed class ContactComparerTests
  {
      [Theory]
      [InlineData("alice@example.com", "Alice Example")]
      [InlineData("bob@example.com", "Bob Example")]
      public void Match_WithKnownEmail_ReturnsContact(string email, string expectedName)
      {
          var comparer = new ContactComparer();

          var result = comparer.Match(ContactLookupIndex.Create([...]), email, expectedName);

          Assert.NotNull(result);
      }
  }
  ```

## Fixtures and Test Support

- DO keep helpers, fakes, mocks, and fixtures private and nested when specific to one test class. Extract shared fixture or support files when multiple test classes need the same setup; a substantial integration fixture may warrant a separate file, but do not extract solely to shorten a test class.
