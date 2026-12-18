# NotesApi

## Setup

1. Create/update the database: run `schema.sql` in SSMS or
   `sqlcmd -S localhost\SQLEXPRESS -E -i schema.sql` (safe to re-run; it only creates what's missing).
2. Adjust the connection string in `appsettings.json` if your instance name differs.
3. Set the JWT signing key (kept out of source control, 32+ characters):
   ```bash
   dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)"
   ```
4. `dotnet run`

In production, set the key with the environment variable `Jwt__Key` instead.

## Usage

```bash
# register (username 3-100 chars, password 8+ chars)
curl -X POST http://localhost:5000/auth/register -H "Content-Type: application/json" \
     -d '{"username":"alice","password":"correct-horse-battery"}'

# log in -> returns {"token": "...", "expiresAt": "..."}
curl -X POST http://localhost:5000/auth/login -H "Content-Type: application/json" \
     -d '{"username":"alice","password":"correct-horse-battery"}'

# use the token on every /notes call
TOKEN="paste-token-here"

curl -X POST http://localhost:5000/notes -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"title":"Groceries","body":"Milk, eggs"}'

curl http://localhost:5000/notes -H "Authorization: Bearer $TOKEN"

curl -X PUT http://localhost:5000/notes/1 -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"title":"Groceries (updated)","body":"Milk, eggs, bread"}'

# share note 1 with another registered user
curl -X POST http://localhost:5000/notes/1/share -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"user":"bob"}'

curl -X DELETE http://localhost:5000/notes/1 -H "Authorization: Bearer $TOKEN"
```

Requests to `/notes` without a valid token return 401. Tokens expire after `Jwt:ExpiryMinutes` (default 60); log in again to get a new one.

## Teams

Re-run `schema.sql` to add the team tables. If you created the team tables before team leads existed, run `migrations/001_team_lead.sql` once to upgrade them. Everyone on a team can read the notes shared with it;
only a note's creator (`owner` in the response) can edit, delete or share it.

```bash
# create a team (you become its lead by default)
curl -X POST http://localhost:5000/teams -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"name":"Design"}'

# create a team for someone else to lead (you are not added to it, so you won't have access)
curl -X POST http://localhost:5000/teams -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"name":"Design","lead":"carol"}'

# add a registered user (team lead only)
curl -X POST http://localhost:5000/teams/1/members -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"user":"bob"}'

# my teams / team details with members
curl http://localhost:5000/teams -H "Authorization: Bearer $TOKEN"
curl http://localhost:5000/teams/1 -H "Authorization: Bearer $TOKEN"

# share note 1 with the team (you must own the note and belong to the team)
curl -X POST http://localhost:5000/notes/1/share/team -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"teamId":1}'

# all notes shared with team 1 (members only)
curl http://localhost:5000/teams/1/notes -H "Authorization: Bearer $TOKEN"

# stop sharing note 1 with team 1
curl -X DELETE http://localhost:5000/notes/1/share/team/1 -H "Authorization: Bearer $TOKEN"

# remove bob (team lead only)
curl -X DELETE http://localhost:5000/teams/1/members/bob -H "Authorization: Bearer $TOKEN"

# hand the lead role to another member (team lead only)
curl -X PUT http://localhost:5000/teams/1/lead -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"user":"bob"}'

# delete the team (team lead only)
curl -X DELETE http://localhost:5000/teams/1 -H "Authorization: Bearer $TOKEN"
```

`GET /notes` now also includes notes shared with any team you belong to. Leaving or being removed
from a team removes your access to its notes immediately.

## Tests

Controller unit tests live in `../NotesApi.Tests` (xUnit + Moq). They mock the service interfaces, so no database is needed:

```bash
dotnet test ../NotesApi.Tests
```

Only the team lead can add or remove members, assign a new lead, or delete the team. The lead can't be removed; assign a new lead first. Other members get a 403 when they try.
