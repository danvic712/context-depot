# Repository instructions

## Tests must run without a database

Do not add tests that require, start, or connect to a database. This includes PostgreSQL integration tests, containerized or temporary databases, and tests enabled by optional connection strings. Do not reintroduce database test fixtures or provision database services for the test suite.

Use fakes or mocks at the persistence boundary. Offline checks of EF Core model metadata or generated SQL are allowed if they never open a database connection.
