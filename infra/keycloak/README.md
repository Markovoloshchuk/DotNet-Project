# Arnika Keycloak Infrastructure

This Pulumi project provisions the Keycloak configuration used by
the Arnika microservices platform.

## Infrastructure

- Realm: DevRealmDrivers
- OIDC clients:
  - appointments.postman
  - appointments.swagger
  - appointments.bff
- Test users:
  - alice: admin
  - bob: manager, user
- Realm roles:
  - admin
  - manager
  - user
  - guest
- Resource Servers:
  - appointments-api
  - catalog-api
  - payments-api

## Authorization

Appointments:
- read: admin, manager, user
- create: admin, user
- update: admin, manager
- delete: admin
- approve: admin, manager

Catalog:
- read: admin, manager, user, guest
- create: admin
- update: admin, manager
- delete: admin
- publish: admin, manager

Payments:
- read: admin
- process: admin
- refund: admin

## Prerequisites

- Node.js LTS
- npm
- Pulumi CLI
- Docker
- Aspire AppHost with Keycloak integration

## Provider authentication

The local development stack uses the Keycloak master realm
and the built-in admin-cli client for Pulumi provider authentication.

This is a development-only configuration.
For production, use a dedicated confidential service account
with the minimum required Keycloak administrative permissions.

## Secrets

The following values are stored in Pulumi encrypted configuration:

- keycloak:password
- alicePassword
- bobPassword
- bffClientSecret

The Keycloak administrator password is also stored in
Platform.AppHost User Secrets.

No credentials are stored in source files.

## Deploy

Start the Aspire AppHost first so that Keycloak is available
on http://localhost:8080.

From this directory:

```bash
npm install
pulumi stack init dev
pulumi preview
pulumi up


Outputs
The stack exports:
- realmName
- issuerUrl
- postmanClientId
- swaggerClientId
- bffClientId
- Resource Server client IDs
Destroy
pulumi destroy


This removes the resources managed by this Pulumi stack.

### 7. Налаштування секретів

Для локального середовища потрібно використати один і той самий пароль адміністратора в Aspire та Pulumi.

Підготуй секрети. Вводь паролі, які зможеш зберегти для подальшого використання. Паролі Alice і Bob мають містити щонайменше 12 символів відповідно до налаштованої політики Realm.

```bash
read -rsp "Keycloak admin password: " KEYCLOAK_ADMIN_PASSWORD
echo

read -rsp "Alice password: " ALICE_PASSWORD
echo

read -rsp "Bob password: " BOB_PASSWORD
echo

read -rsp "Appointments BFF client secret: " BFF_CLIENT_SECRET
echo