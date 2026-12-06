#!/bin/bash
# EF Core migration helper. Usage: ./deploy/scripts/add-migration.sh "MigrationName"
set -e
if [ -z "$1" ]; then
  echo "Usage: ./deploy/scripts/add-migration.sh \"MigrationName\""
  exit 1
fi

dotnet tool restore
# DataAccess is its own startup project: it references EF Design and has a design-time DbContext factory.
PROJECT=src/IncidentInvestigator.Infrastructure.DataAccess/IncidentInvestigator.Infrastructure.DataAccess.csproj
dotnet ef migrations add "$1" \
  --project "$PROJECT" \
  --startup-project "$PROJECT" \
  --context InvestigatorDbContext \
  --output-dir Migrations
