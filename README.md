# Adobe UMAPI Proof of Concept

A lightweight ASP.NET Core Web API that integrates with Adobe User Management API (UMAPI) to authenticate, retrieve, create, and delete Adobe users.

## Overview

This project demonstrates how to interact with Adobe UMAPI using a .NET backend. It provides REST endpoints for common user management operations and serves as a foundation for building a License Management System.

Current functionality includes:

* Adobe IMS authentication using Client Credentials
* Access token caching and renewal
* Retrieve Adobe users
* Retrieve a specific user
* Check if a user exists
* Create Adobe users
* Delete Adobe users
* Swagger UI for testing endpoints
* Centralized Adobe API error handling

## Tech Stack

* .NET 8 / ASP.NET Core
* Adobe User Management API (UMAPI)
* Adobe IMS Authentication
* Swagger / OpenAPI

## Project Structure

```text
Program.cs
│
├── API endpoint definitions
├── Dependency injection
├── Swagger configuration
└── Error handling middleware

AdobeApi.cs
│
├── Adobe authentication
├── Token management
├── User retrieval
├── User creation
├── User deletion
└── Adobe API communication
```

## Configuration

Add the following section to `appsettings.json`:

```json
{
  "Adobe": {
    "ClientId": "<CLIENT_ID>",
    "ClientSecret": "<CLIENT_SECRET>",
    "OrgId": "<ORG_ID>",
    "Scopes": "openid,AdobeID,user_management_sdk",
    "ImsTokenUrl": "https://ims-na1.adobelogin.com/ims/token/v2",
    "UmapiBaseUrl": "https://usermanagement.adobe.io/v2/usermanagement"
  }
}
```

## Running the Application

```bash
dotnet restore
dotnet build
dotnet run
```

Navigate to:

```text
https://localhost:<port>/swagger
```

to access the Swagger UI.

## Available Endpoints

### Authentication Test

```http
GET /auth/test
```

Verifies connectivity with Adobe IMS and retrieves an access token.

---

### Retrieve Users

```http
GET /users?page=0
```

Returns a paginated list of Adobe users.

---

### Retrieve User

```http
GET /users/{email}
```

Returns details for a specific Adobe user.

---

### Check User Exists

```http
GET /users/{email}/exists
```

Returns whether the specified user exists.

---

### Create User

```http
POST /users
```

Example request body:

```json
{
  "email": "john.doe@company.com",
  "firstName": "John",
  "lastName": "Doe",
  "country": "US",
  "type": "enterpriseID"
}
```

Supported user types:

* enterpriseID
* federatedID
* adobeID

Validation-only mode:

```http
POST /users?testOnly=true
```

---

### Delete User

```http
DELETE /users/{email}
```

Optional parameters:

```text
deleteAccount=true
testOnly=true
```

Example:

```http
DELETE /users/john.doe@company.com?deleteAccount=true
```

## Error Handling

Adobe API errors are automatically converted into structured JSON responses:

```json
{
  "error": "Adobe API error",
  "statusCode": 400,
  "adobeResponse": "..."
}
```

## Future Enhancements

This proof of concept is intended to serve as the backend foundation for a License Management System. Planned enhancements include:

* License assignment automation
* License removal automation
* Product entitlement management
* User activity reporting
* Inactive user license reclamation
* Approval workflows
* Dashboard integration
* Entra ID integration
* CyberArk integration
* Audit logging


