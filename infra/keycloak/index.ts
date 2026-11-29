import * as pulumi from "@pulumi/pulumi";
import * as keycloak from "@pulumi/keycloak";

const config = new pulumi.Config();
const keycloakConfig = new pulumi.Config("keycloak");

const keycloakUrl = keycloakConfig.require("url");

const alicePassword = config.requireSecret("alicePassword");
const bobPassword = config.requireSecret("bobPassword");
const bffClientSecret = config.requireSecret("bffClientSecret");

// -----------------------------------------------------------------------------
// Realm
// -----------------------------------------------------------------------------

const realm = new keycloak.Realm("dev-realm-drivers", {
    realm: "DevRealmDrivers",
    enabled: true,
    displayName: "DevRealmDrivers",
    sslRequired: "none",
    loginWithEmailAllowed: true,
    registrationAllowed: false,
    resetPasswordAllowed: true,
    rememberMe: true,
    passwordPolicy: "length(12)",
    accessCodeLifespan: "5m",
    accessTokenLifespan: "15m",
    ssoSessionIdleTimeout: "30m",
    ssoSessionMaxLifespan: "10h"
});

// -----------------------------------------------------------------------------
// Roles
// -----------------------------------------------------------------------------

type RoleName = "admin" | "manager" | "user" | "guest";

const roles: Record<RoleName, keycloak.Role> = {
    admin: new keycloak.Role("role-admin", {
        realmId: realm.id,
        name: "admin",
        description: "Administrator with full platform permissions"
    }),

    manager: new keycloak.Role("role-manager", {
        realmId: realm.id,
        name: "manager",
        description: "Manager with limited management permissions"
    }),

    user: new keycloak.Role("role-user", {
        realmId: realm.id,
        name: "user",
        description: "Regular platform user"
    }),

    guest: new keycloak.Role("role-guest", {
        realmId: realm.id,
        name: "guest",
        description: "Guest with read-only Catalog access"
    })
};

// -----------------------------------------------------------------------------
// Test users
// -----------------------------------------------------------------------------

const alice = new keycloak.User("alice", {
    realmId: realm.id,
    username: "alice",
    enabled: true,
    email: "alice@example.test",
    emailVerified: true,
    firstName: "Alice",
    lastName: "Administrator",
    initialPassword: {
        value: alicePassword,
        temporary: false
    }
});

const bob = new keycloak.User("bob", {
    realmId: realm.id,
    username: "bob",
    enabled: true,
    email: "bob@example.test",
    emailVerified: true,
    firstName: "Bob",
    lastName: "Manager",
    initialPassword: {
        value: bobPassword,
        temporary: false
    }
});

new keycloak.UserRoles("alice-roles", {
    realmId: realm.id,
    userId: alice.id,
    roleIds: [roles.admin.id]
});

new keycloak.UserRoles("bob-roles", {
    realmId: realm.id,
    userId: bob.id,
    roleIds: [
        roles.manager.id,
        roles.user.id
    ]
});

// -----------------------------------------------------------------------------
// Client scopes
// -----------------------------------------------------------------------------

const appointmentsManagementScope =
    new keycloak.openid.ClientScope("appointments-management-scope", {
        realmId: realm.id,
        name: "appointments_mgmt",
        description: "Appointments management scope",
        includeInTokenScope: true,
        includeInOpenidProviderMetadata: true
    });

const catalogManagementScope =
    new keycloak.openid.ClientScope("catalog-management-scope", {
        realmId: realm.id,
        name: "catalog_mgmt",
        description: "Catalog management scope",
        includeInTokenScope: true,
        includeInOpenidProviderMetadata: true
    });

// -----------------------------------------------------------------------------
// Interactive clients
// -----------------------------------------------------------------------------

const postmanClient = new keycloak.openid.Client(
    "appointments-postman-client",
    {
        realmId: realm.id,
        clientId: "appointments.postman",
        name: "Appointments Postman",
        enabled: true,
        accessType: "PUBLIC",
        standardFlowEnabled: true,
        implicitFlowEnabled: false,
        directAccessGrantsEnabled: false,
        serviceAccountsEnabled: false,
        pkceCodeChallengeMethod: "S256",
        validRedirectUris: [
            "https://oauth.pstmn.io/v1/callback"
        ],
        webOrigins: [
            "https://oauth.pstmn.io"
        ],
        consentRequired: true,
        fullScopeAllowed: true
    }
);

const swaggerClient = new keycloak.openid.Client(
    "appointments-swagger-client",
    {
        realmId: realm.id,
        clientId: "appointments.swagger",
        name: "Appointments Swagger",
        enabled: true,
        accessType: "PUBLIC",
        standardFlowEnabled: true,
        implicitFlowEnabled: false,
        directAccessGrantsEnabled: false,
        serviceAccountsEnabled: false,
        pkceCodeChallengeMethod: "S256",
        validRedirectUris: [
            "https://localhost:7141/swagger/oauth2-redirect.html",
            "http://localhost:5130/swagger/oauth2-redirect.html"
        ],
        webOrigins: [
            "https://localhost:7141",
            "http://localhost:5130"
        ],
        consentRequired: true,
        fullScopeAllowed: true
    }
);

const bffClient = new keycloak.openid.Client(
    "appointments-bff-client",
    {
        realmId: realm.id,
        clientId: "appointments.bff",
        name: "Appointments Backend For Frontend",
        enabled: true,
        accessType: "CONFIDENTIAL",
        clientSecretWo: bffClientSecret,
        clientSecretWoVersion: "1",
        standardFlowEnabled: true,
        implicitFlowEnabled: false,
        directAccessGrantsEnabled: false,
        serviceAccountsEnabled: false,
        pkceCodeChallengeMethod: "S256",
        validRedirectUris: [
            "https://localhost:7200/signin-oidc"
        ],
        validPostLogoutRedirectUris: [
            "https://localhost:7200/signout-callback-oidc"
        ],
        webOrigins: [
            "https://localhost:7200"
        ],
        consentRequired: true,
        fullScopeAllowed: true
    }
);

// -----------------------------------------------------------------------------
// Client scope assignments
// -----------------------------------------------------------------------------

const defaultClientScopes = [
    "profile",
    "email",
    "roles",
    "web-origins"
];

const optionalClientScopes = [
    "address",
    "phone",
    "offline_access",
    "microprofile-jwt",
    appointmentsManagementScope.name,
    catalogManagementScope.name
];

new keycloak.ClientScopeAssignments(
    "postman-client-scopes",
    {
        realmId: realm.id,
        clientId: postmanClient.id,
        defaultScopes: defaultClientScopes,
        optionalScopes: optionalClientScopes
    }
);

new keycloak.ClientScopeAssignments(
    "swagger-client-scopes",
    {
        realmId: realm.id,
        clientId: swaggerClient.id,
        defaultScopes: defaultClientScopes,
        optionalScopes: optionalClientScopes
    }
);

new keycloak.ClientScopeAssignments(
    "bff-client-scopes",
    {
        realmId: realm.id,
        clientId: bffClient.id,
        defaultScopes: defaultClientScopes,
        optionalScopes: optionalClientScopes
    }
);

// -----------------------------------------------------------------------------
// Access token protocol mappers
// -----------------------------------------------------------------------------

const interactiveClients = [
    {
        key: "postman",
        client: postmanClient
    },
    {
        key: "swagger",
        client: swaggerClient
    },
    {
        key: "bff",
        client: bffClient
    }
];

const apiAudiences = [
    "appointments-api",
    "catalog-api",
    "payments-api"
];

for (const entry of interactiveClients) {
    // Flatten realm roles to the "role" JWT claim.
    new keycloak.openid.UserRealmRoleProtocolMapper(
        `${entry.key}-realm-role-mapper`,
        {
            realmId: realm.id,
            clientId: entry.client.id,
            name: `${entry.key}-realm-roles`,
            claimName: "role",
            claimValueType: "String",
            multivalued: true,
            addToAccessToken: true,
            addToIdToken: false,
            addToTokenIntrospection: true,
            addToUserinfo: false
        }
    );

    // Add API audiences to access tokens.
    for (const audience of apiAudiences) {
        new keycloak.openid.AudienceProtocolMapper(
            `${entry.key}-${audience}-audience-mapper`,
            {
                realmId: realm.id,
                clientId: entry.client.id,
                name: `${entry.key}-${audience}-audience`,
                includedCustomAudience: audience,
                addToAccessToken: true,
                addToIdToken: false,
                addToTokenIntrospection: true
            }
        );
    }
}

// -----------------------------------------------------------------------------
// Authorization model
// -----------------------------------------------------------------------------

interface ActionDefinition {
    name: string;
    displayName: string;
    allowedRoles: RoleName[];
}

interface ApiDefinition {
    key: string;
    clientId: string;
    displayName: string;
    resourceName: string;
    resourceUri: string;
    actions: ActionDefinition[];
}

const apiDefinitions: ApiDefinition[] = [
    {
        key: "appointments",
        clientId: "appointments-api",
        displayName: "Appointments API",
        resourceName: "appointments-resource",
        resourceUri: "/api/appointments/*",
        actions: [
            {
                name: "read",
                displayName: "Read appointments",
                allowedRoles: ["admin", "manager", "user"]
            },
            {
                name: "create",
                displayName: "Create appointments",
                allowedRoles: ["admin", "user"]
            },
            {
                name: "update",
                displayName: "Update appointments",
                allowedRoles: ["admin", "manager"]
            },
            {
                name: "delete",
                displayName: "Delete appointments",
                allowedRoles: ["admin"]
            },
            {
                name: "approve",
                displayName: "Approve appointments",
                allowedRoles: ["admin", "manager"]
            }
        ]
    },
    {
        key: "catalog",
        clientId: "catalog-api",
        displayName: "Catalog API",
        resourceName: "catalog-resource",
        resourceUri: "/api/catalog/*",
        actions: [
            {
                name: "read",
                displayName: "Read Catalog",
                allowedRoles: ["admin", "manager", "user", "guest"]
            },
            {
                name: "create",
                displayName: "Create Catalog products",
                allowedRoles: ["admin"]
            },
            {
                name: "update",
                displayName: "Update Catalog products",
                allowedRoles: ["admin", "manager"]
            },
            {
                name: "delete",
                displayName: "Delete Catalog products",
                allowedRoles: ["admin"]
            },
            {
                name: "publish",
                displayName: "Publish Catalog products",
                allowedRoles: ["admin", "manager"]
            }
        ]
    },
    {
        key: "payments",
        clientId: "payments-api",
        displayName: "Payments API",
        resourceName: "payments-resource",
        resourceUri: "/api/payments/*",
        actions: [
            {
                name: "read",
                displayName: "Read payments",
                allowedRoles: ["admin"]
            },
            {
                name: "process",
                displayName: "Process payments",
                allowedRoles: ["admin"]
            },
            {
                name: "refund",
                displayName: "Refund payments",
                allowedRoles: ["admin"]
            }
        ]
    }
];

// -----------------------------------------------------------------------------
// Resource Server provisioning
// -----------------------------------------------------------------------------

function configureResourceServer(
    definition: ApiDefinition
): void {
    const resourceServer = new keycloak.openid.Client(
        `${definition.key}-resource-server`,
        {
            realmId: realm.id,
            clientId: definition.clientId,
            name: definition.displayName,
            enabled: true,
            accessType: "CONFIDENTIAL",
            standardFlowEnabled: false,
            implicitFlowEnabled: false,
            directAccessGrantsEnabled: false,
            serviceAccountsEnabled: true,
            authorization: {
                policyEnforcementMode: "ENFORCING",
                decisionStrategy: "AFFIRMATIVE"
            }
        }
    );

    const scopesByName = new Map<
        string,
        keycloak.openid.ClientAuthorizationScope
    >();

    for (const action of definition.actions) {
        const scope =
            new keycloak.openid.ClientAuthorizationScope(
                `${definition.key}-${action.name}-scope`,
                {
                    realmId: realm.id,
                    resourceServerId: resourceServer.resourceServerId,
                    name: action.name,
                    displayName: action.displayName
                }
            );

        scopesByName.set(action.name, scope);
    }

    const protectedResource =
        new keycloak.openid.ClientAuthorizationResource(
            `${definition.key}-authorization-resource`,
            {
                realmId: realm.id,
                resourceServerId: resourceServer.resourceServerId,
                name: definition.resourceName,
                displayName: definition.displayName,
                uris: [
                    definition.resourceUri
                ],
                scopes: definition.actions.map(
                    action => action.name
                )
            }
        );

    for (const action of definition.actions) {
        const authorizationScope = scopesByName.get(action.name);

        if (!authorizationScope) {
            throw new Error(
                `Authorization scope '${action.name}' was not created.`
            );
        }

        const rolePolicies = action.allowedRoles.map(roleName =>
            new keycloak.openid.ClientRolePolicy(
                `${definition.key}-${action.name}-${roleName}-policy`,
                {
                    realmId: realm.id,
                    resourceServerId: resourceServer.resourceServerId,
                    name:
                        `${definition.key}-${action.name}-${roleName}`,
                    description:
                        `Allows ${roleName} to ${action.name} ${definition.key}`,
                    type: "role",
                    logic: "POSITIVE",
                    decisionStrategy: "UNANIMOUS",
                    roles: [
                        {
                            id: roles[roleName].id,
                            required: true
                        }
                    ]
                }
            )
        );

        new keycloak.openid.ClientAuthorizationPermission(
            `${definition.key}-${action.name}-permission`,
            {
                realmId: realm.id,
                resourceServerId: resourceServer.resourceServerId,
                name:
                    `${definition.key}-${action.name}-permission`,
                description:
                    `${action.displayName} permission`,
                type: "scope",
                decisionStrategy: "AFFIRMATIVE",
                resources: [
                    protectedResource.id
                ],
                scopes: [
                    authorizationScope.name
                ],
                policies: rolePolicies.map(policy => policy.id)
            }
        );
    }
}

apiDefinitions.forEach(configureResourceServer);

// -----------------------------------------------------------------------------
// Stack outputs
// -----------------------------------------------------------------------------

export const realmName = realm.realm;

export const issuerUrl =
    pulumi.interpolate`${keycloakUrl}/realms/DevRealmDrivers`;

export const postmanClientId = postmanClient.clientId;
export const swaggerClientId = swaggerClient.clientId;
export const bffClientId = bffClient.clientId;

export const appointmentsResourceServerClientId = "appointments-api";
export const catalogResourceServerClientId = "catalog-api";
export const paymentsResourceServerClientId = "payments-api";