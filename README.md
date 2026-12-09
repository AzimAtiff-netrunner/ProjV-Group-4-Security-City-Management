ProjV-Group-4-Security-City-Management
This is part of a Enterprise Project, where we implement the Security service of our City Management system.


Stack:
    
    Frontend: React, Typescript, vite
    Frontend testing: vitest, react testing library
    Backend: ASP.NET core web API, C#
    Backend testing: xUnit
    Database: SQL server with EF core

Prerequisites:

    Node.js and npm
    .NET 8 SDK
    Git
    docker

How to run: 

    Frontend: 
        cd frontend
        npm install 
        npm run dev

    Backend: 
        
        docker running in the background (docker desktop recommended)
        docker compose up --build (from root)
        To rebuild: docker compose up --build -d security-api
    
    JWT: 
        node scripts\make-dev-token.js admin

    Tests: 
        frontend: npm test
        backend: dotnet test (from root)

    database: 
        
        docker compose up -d mysql (initialize)
        docker compose exec mysql mysql -u security_app -p security_db (enter application password when asked)
        SHOW TABLES; (shows tables in database)
        run different types of queries if needed.

    Doxygen:
        - doxygen Doxyfile

Important: run the backend before the frontend

## Transport road-closure integration

The Security API forwards only road-closure **create**, **update**, and **resolve** operations to the Transport service. It does not call Transport GET endpoints.

Configure these values in the root `.env` file (copy `.env.example` first):

- `REGISTRATION_SERVICE_USERNAME`: dedicated Registration service account username.
- `REGISTRATION_SERVICE_PASSWORD`: that account's password. The Registration team must assign it the **Security Admin** role.
- `TRANSPORT_SERVICE_URL`: Transport API base URL (defaults to the class Transport service URL).

Do not commit `.env` or put service-account credentials in source code. The service account should be separate from personal accounts.

The Registration token provider authenticates through `api/login/authenticate`, caches the returned JWT until shortly before its `exp` time, and refreshes it when needed. The Transport client sends the token as `Authorization: Bearer <token>` and retries once after a `401`. A `403` is returned as an upstream integration failure; it normally means the account is missing the required role.

### Road-closure endpoints

All three endpoints require the caller to be authenticated as a Security Administrator in the Security service. The `{callId}` must identify an existing Security call.

- `POST /api/security/v1/calls/{callId}/road-closures` creates a closure.
- `PUT /api/security/v1/calls/{callId}/road-closures` updates the closure.
- `POST /api/security/v1/calls/{callId}/road-closures/resolve` resolves the closure.


