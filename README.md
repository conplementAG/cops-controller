# cops controller
## Introduction

This is the Kubernetes Controller implementation for Conplement CoreOps specific Kubernetes extensions. Can be seen as a backend to the companion project [copsctl](https://github.com/conplementAG/copsctl)

This project is "based" on [metacontroller](https://github.com/GoogleCloudPlatform/metacontroller) and written in C#, mainly for three reasons:

- Metacontroller is the simplest custom controller approach in Kubernetes, and offers easy parent / child resource tracking
- Metacontroller integrates with "business" code via webhooks, which leaves us free to select any language for the implementation
- [Azure Dev Spaces](https://docs.microsoft.com/en-us/azure/dev-spaces/), an excelent tool for development / debugging in Kubernetes, works at the moment the best with C#
- [Telepresence](https://telepresence.io) an excelent tool for development / debugging controller within Kubernetes 

## Setup

Check the instructions on the [release page](https://github.com/conplementAG/cops-controller/releases).

The custom resource definitions are not part of the Helm chart, install them with `kubectl apply -f deployment/crds`.

The controller logs at level `Error` by default; `copsController.logLevel` in the Helm chart (environment variable `Serilog__MinimumLevel`) raises it, e.g. to `Information` to see every sync or `Verbose` to dump the metacontroller requests and responses.

## Custom resources

### CopsNamespace

Creates a namespace including the RBAC for its administrators and a default limit range. See `deployment/crds/copsnamespace.crd.yaml` for the schema.

### CopsTraefikSiteShieldMiddleware

Generates a [Traefik Middleware](https://doc.traefik.io/traefik/reference/routing-configuration/http/middlewares/ipallowlist/) of type `ipAllowList` whose `sourceRange` contains the current and the proposed CIDRs of an [Akamai SiteShield](https://techdocs.akamai.com/site-shield/docs) map, so that only traffic coming through Akamai reaches the service. The Middleware gets the same name and namespace as the resource and is refreshed from the Akamai Site Shield API once a day (`siteShield.resyncPeriodSeconds`); a failed sync is retried every 5 minutes until it succeeds.

#### Prerequisites

- The Traefik CRDs (`middlewares.traefik.io`) are installed in the cluster, as on every cops cluster. Without them Metacontroller reports a `CreateError` event for the `cops-controller-siteshield` CompositeController and only that controller stays inactive.
- Metacontroller is allowed to manage `middlewares.traefik.io` (the default Metacontroller chart grants all permissions).
- See `deployment/cops-controller/values.yaml` for the `siteShield` values (resync period, secret name).

#### Credentials

Every resource uses its own Akamai credentials: an [EdgeGrid API client](https://techdocs.akamai.com/developer/docs/authenticate-with-edgegrid) with access to the Site Shield API, stored in a secret named `akamai-siteshield-credentials` in the namespace of the resource. The secret either has the four keys of the `.edgerc` file:

```sh
kubectl create secret generic akamai-siteshield-credentials -n myapp \
  --from-literal=host=akab-xxxxxxxx.luna.akamaiapis.net \
  --from-literal=client_token=akab-... \
  --from-literal=client_secret=... \
  --from-literal=access_token=akab-...
```

or one key `edgerc` with the content of an `.edgerc` file, whose `[default]` section is used (`kubectl create secret generic akamai-siteshield-credentials -n myapp --from-file=edgerc=~/.edgerc`):

```yaml
apiVersion: v1
kind: Secret
metadata:
  name: akamai-siteshield-credentials
  namespace: myapp
stringData:
  edgerc: |
    [default]
    client_secret = ...
    host = akab-xxxxxxxx.luna.akamaiapis.net
    access_token = akab-...
    client_token = akab-...
```

cops-controller is only allowed to read secrets with exactly this name (ClusterRole restricted by `resourceNames`). The name can be changed with `siteShield.credentialsSecretName`.

#### Example

```yaml
apiVersion: coreops.conplement.cloud/v1
kind: CopsTraefikSiteShieldMiddleware
metadata:
  name: siteshield
  namespace: myapp
spec:
  mapId: 12345                # id of the Akamai SiteShield map
  additionalSourceRanges:     # optional, allowed in addition to the Akamai ranges
  - 10.0.0.0/8
  ipStrategy:                 # optional, passed through to the Middleware
    depth: 1
```

The generated Middleware `myapp/siteshield` is referenced from an `IngressRoute` like any other middleware. A Middleware with the name of the resource must not exist before the resource is created.

#### Status

`kubectl get ctsm -n myapp` shows the map id, the state and the number of CIDRs. `status.message` explains an `Error` state (secret missing, unknown map id, API not reachable, ...). In state `Error` an existing Middleware is kept unchanged and the sync is retried after 5 minutes. `status.lastCidrChange` is the time of the last change of the generated `sourceRange`, `status.acknowledged` tells whether the proposed CIDRs of the map have already been acknowledged in Akamai.

Troubleshooting: `kubectl describe ctsm <name> -n <namespace>`, the cops-controller logs, `kubectl describe compositecontroller cops-controller-siteshield` (e.g. an event `CreateError` when the Traefik CRDs are missing) and the Metacontroller logs.

## Development

For developing, we use Visual Studio Code and Telepresence (intercepting cluster workload and redirect traffic to local service).

1. Create / update your cops cluster to the latest state. Metacontroller, which is required for this controller to work, is delivered out of the box.

2. Install / setup telepresence in your cluster

`telepresence helm install` to install telepresence
`telepresence intercept cops-controller -n coreops-cops-controller --port 5000:80` intercept the cops-controller service 

Make sure you are running a version of cops-controller locally listing to port 5000 ( see 5. )

3. Deploy the custom resource definitions `kubectl apply -f deployment/crds`

4. Install / setup Visual Studio Code with following extensions:
    - C#
    - Docker
    - NuGet Package Manager

    Also, you might have issues with C# and .NET Core unless you install the dotnet core build tools as well: https://github.com/OmniSharp/omnisharp-roslyn/issues/1311#issuecomment-428361674

5. Run `dotnet restore` / `dotnet build` and you are ready to go. `dotnet test` runs the unit tests in `tests/ConplementAG.CopsController.Tests`.

Hints on development:
 - When running inside Kubernetes, follow both metacontroller and this container logs. Metacontroller logs can be reached via `kubectl logs metacontroller-0 -n metacontroller -f` or a similar command.
 - The CopsTraefikSiteShieldMiddleware sync reads the credentials secret through the Kubernetes API: inside the cluster with the service account of the pod, locally with the current kubeconfig context.
 - The component tests (`run_tests.sh`) only validate the CRD schema of CopsTraefikSiteShieldMiddleware, because they must not depend on the Traefik CRDs. The sync itself is covered by the unit tests and has to be checked manually on a cluster with Traefik.
