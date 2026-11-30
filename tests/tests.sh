#!/bin/bash
set -e -o pipefail

function fail {
    colorecho "RED" "$1"
    exit 1
}

function success {
    colorecho "GREEN" "$1"
}

function logTestStarted {
    colorecho "YELLOW" "$1"
}

#########################################################################
#                               Globals                                 #
#########################################################################

serviceAccountsNamespace="default"
darthVaderAccount="cops-controller-darth-vader"
kyloRenAccount="cops-controller-kylo-ren"
namespaceAdminRole="${4:-devops-namespace-admin}"

#########################################################################
#                           Arrange helpers                             #
#########################################################################
function setupCluster {
    installController=$1
    repository=$2
    tag=$3
    role=$4

    if [ $installController == "yes" ]; then
        # ensure metacontroller dependency in the cluster (v0.4.0 used v1beta1 CRDs removed in k8s 1.22+;
        # project moved to metacontroller/metacontroller and is now distributed via Helm)
        helm upgrade --install metacontroller oci://ghcr.io/metacontroller/metacontroller-helm \
            --version=4.15.0 \
            --namespace metacontroller \
            --create-namespace \
            --skip-crds \
            --wait

        # install cops controller via the local chart
        copsControllerNamespace="coreops-cops-controller-component-test"
        kubectl apply -f deployment/crds
        kubectl create namespace $copsControllerNamespace --dry-run=client -o yaml | kubectl apply -f -

        # uninstall cops-controller from any namespace it may already occupy (cluster-scoped resources
        # like ClusterRoles cannot be owned by two releases simultaneously)
        for ns in $(helm list -A -o json 2>/dev/null | python3 -c "import json,sys; [print(r['namespace']) for r in json.load(sys.stdin) if r['name']=='cops-controller']" 2>/dev/null); do
            helm uninstall cops-controller --namespace $ns --wait 2>/dev/null || true
        done

        helm upgrade --install --wait --timeout 60s --namespace $copsControllerNamespace \
            --set image.repository=$repository \
            --set image.tag=$tag \
            --set copsController.namespaceAdminRole=$role \
            cops-controller deployment/cops-controller
    fi
}

function setupTheEmpireServiceAccounts {
    setupServiceAccount $darthVaderAccount $serviceAccountsNamespace
    setupServiceAccount $kyloRenAccount $serviceAccountsNamespace
}

function setupServiceAccount {
    testAccount=$1
    testAccountNamespace=$2

    # create account
    kubectl create serviceaccount $testAccount -n $testAccountNamespace --dry-run=client -o yaml | kubectl apply -f -

    # create a token for the service account (works with k8s 1.24+ which no longer auto-creates SA secrets)
    token=$(kubectl create token $testAccount -n $testAccountNamespace)
    kubectl config set-credentials $testAccount --token=$token

    # create the new kubeconfig context
    kubectl config set-context $testAccount --user=$testAccount --cluster=$(kubectl config view --minify -o jsonpath={.clusters[0].name})

    # bind the test service account to initial rights as the users have them
    cat "tests/0-test-rights.yaml" | sed "s/{{SERVICE_ACCOUNT}}/$testAccount/g" \
     | sed "s/{{SERVICE_ACCOUNT_NAMESPACE}}/$testAccountNamespace/g" \
     | sed "s/{{BINDING_NAME}}/copsnamespace-creator-binding-$testAccount/g" \
     | kubectl apply -f -
}

#########################################################################
#                           Assert helpers                              #
#########################################################################
function ensureAccessToNamespace {
    namespaceName=$1

    # we have to retry here because it might take a second or two to create the namespace
    n=1
    until [ $n -ge 15 ]
    do
        echo "Attempting to test namespace access and list basic namespace resources... Attempt $n out of 15."
        
        hasFailed="no"
        kubectl describe ns $namespaceName || hasFailed="yes"
        kubectl get pods,svc,deploy -n $namespaceName || hasFailed="yes"

        if [ $hasFailed == "no" ]; then
            break
        fi

        n=$[$n+1]
        sleep 2
    done

    # last check after all attempts so that we can pipe the failure correctly
    kubectl describe ns $namespaceName || fail "It was expected that the namespace setup is completed at this point."
    kubectl get pods,svc,deploy -n $namespaceName || fail "It was expected that the namespace setup is completed at this point."
}

function ensureAllResourcesAreSupported {
    namespaceName=$1

    # IMPORTANT
    # you should not test custom CRD resources here, because that is an additional test dependency which might
    # come in conflict with existing CRDs, depending on the cluster where this test is run
    cat "tests/allowed-resources/rbac.yaml" | sed "s/{{NAMESPACE}}/$namespaceName/g" \
     | kubectl apply -f -
    cat "tests/allowed-resources/networking.yaml" | sed "s/{{NAMESPACE}}/$namespaceName/g" \
     | kubectl apply -f -
}

function expectApplyToFail {
    hasFailed="no"

    kubectl apply -f $1 || hasFailed="yes"

     if [ $hasFailed == "no" ]; then
        fail "$1 succeeded, which was unexpected!"
    fi
}

#########################################################################
#                              The Tests                                #
#########################################################################

function test_noAccessPerDefault {
    logTestStarted ${FUNCNAME[0]}

    kubectl config use-context $darthVaderAccount

    authOutput=$(kubectl auth can-i get pods -n default) || success "No access in default, good"
    
    if [ $authOutput != "no" ]; then
        fail "Listing pods in default as darth vader should have failed!"
    fi

    authOutput=$(kubectl auth can-i get pods -n kube-system) || success "No access in kube-system, good"
    
    if [ $authOutput != "no" ]; then
        fail "Listing pods in kube-system as darth vader should have failed!"
    fi
}

function test_validDefinitions {
    logTestStarted ${FUNCNAME[0]}

    kubectl apply -f tests/valid-definitions

    # names here have to match those in yaml files
    ensureAccessToNamespace "test-valid-ns-1-typical-with-non-existing-sa"
    ensureAccessToNamespace "test-valid-ns-2-only-users"
    ensureAccessToNamespace "test-valid-ns-3-lot-of-users-and-sa"
    ensureAccessToNamespace "test-valid-ns-4-version2"

    # CopsTraefikSiteShieldMiddleware definitions are only validated against the CRD schema here: syncing them needs
    # the traefik CRDs and Akamai credentials, which must not become a test dependency (see ensureAllResourcesAreSupported)
    kubectl get ctsm test-valid-ctsm-1-full -n default || fail "Expected the valid CopsTraefikSiteShieldMiddleware definition 5.yaml to be accepted."
    kubectl get ctsm test-valid-ctsm-2-minimal -n default || fail "Expected the valid CopsTraefikSiteShieldMiddleware definition 6.yaml to be accepted."
}

function test_invalidDefinitions {
    logTestStarted ${FUNCNAME[0]}

    hasFailed="no"

    expectApplyToFail "tests/invalid-definitions/1.yaml" 
    expectApplyToFail "tests/invalid-definitions/2.yaml" 
    expectApplyToFail "tests/invalid-definitions/3.yaml" 
    expectApplyToFail "tests/invalid-definitions/4.yaml" 
    expectApplyToFail "tests/invalid-definitions/5.yaml" 
    expectApplyToFail "tests/invalid-definitions/6.yaml" 
    expectApplyToFail "tests/invalid-definitions/7.yaml" 

    # CopsTraefikSiteShieldMiddleware
    expectApplyToFail "tests/invalid-definitions/8.yaml"
    expectApplyToFail "tests/invalid-definitions/9.yaml"
    expectApplyToFail "tests/invalid-definitions/10.yaml"
    expectApplyToFail "tests/invalid-definitions/11.yaml"
    expectApplyToFail "tests/invalid-definitions/12.yaml"
}

# Tests following business cases:
# - user can create a cops namespace and gain rights inside it
# - the rights are additionaly tested by deploying different sample k8s resources, which should all succeed
# - all other users are denied access
function test_shouldDeployEmpireCnsWithValidRbac {
    logTestStarted ${FUNCNAME[0]}

    # Arrange
    kubectl config use-context $darthVaderAccount
    namespaceName="empire"

    # Act
    cat "tests/1-empire-cns.yaml" | sed "s/{{SERVICE_ACCOUNT}}/$darthVaderAccount/g" \
     | sed "s/{{SERVICE_ACCOUNT_NAMESPACE}}/$serviceAccountsNamespace/g" \
     | sed "s/{{NAMESPACE}}/$namespaceName/g" \
     | kubectl apply -f -

    # Assert
    ensureAccessToNamespace $namespaceName
    ensureAllResourcesAreSupported $namespaceName

    kubectl config use-context $INITIAL_CONTEXT
    roleRefName=$(kubectl get rolebinding copsnamespace-user -n $namespaceName -o jsonpath='{.roleRef.name}')
    if [ "$roleRefName" != "$namespaceAdminRole" ]; then
        fail "Expected rolebinding roleRef to be $namespaceAdminRole but got $roleRefName"
    fi
    success "RoleBinding roleRef is $namespaceAdminRole as expected"

    # no access for other accounts
    kubectl config use-context $kyloRenAccount
    
    authOutput=$(kubectl auth can-i get pods -n $namespaceName) || success "Kylo ren didn't have access, which was expected :)"
    
    if [ $authOutput != "no" ]; then
        fail "Listing pods as kylo ren should have failed!"
    fi
}

# Tests following business cases:
# - namespace admin user edit the namespace and extend it with additional rbac
function test_shouldUpdateEmpireCnsWithAdditionalRbac {
    logTestStarted ${FUNCNAME[0]}

    # Arrange
    kubectl config use-context $darthVaderAccount
    namespaceName="empire"

    # Act
    cat "tests/2-updated-cns.yaml" | sed "s/{{SERVICE_ACCOUNT}}/$darthVaderAccount/g" \
     | sed "s/{{SERVICE_ACCOUNT_NAMESPACE}}/$testAccountNamespace/g" \
     | sed "s/{{ADDITIONAL_SERVICE_ACCOUNT_NAMESPACE}}/$testAccountNamespace/g" \
     | sed "s/{{ADDITIONAL_SERVICE_ACCOUNT}}/$kyloRenAccount/g" \
     | sed "s/{{NAMESPACE}}/$namespaceName/g" \
     | kubectl apply -f -

    # Assert
    ensureAccessToNamespace $namespaceName # darth should still have access

    # but kylo too
    kubectl config use-context $kyloRenAccount
    ensureAccessToNamespace $namespaceName

    # to check the changes for user accounts, we can only ensure changes were done in RBAC. Real
    # RBAC testing we cannot do because we cannot impersonate user accounts
    kubectl config use-context $INITIAL_CONTEXT
    users=$(kubectl get clusterrolebinding copsnamespace-editor-empire -o jsonpath={.subjects[*].name} --ignore-not-found)
    
    echo "Found users: $users"

    if [[ $users != *"First.User"* ]] || [[ $users == *"Second.User"* ]] || [[ $users != *"Fourth.User"* ]] || [[ $users != *"Third.User"* ]]; then
        fail "Users were not updated correctly."
    fi
}

#########################################################################
#                              Test runner                              #
#########################################################################

setupCluster "$1" "$2" "$3" "$namespaceAdminRole"

setupTheEmpireServiceAccounts

# now we can run all the tests. Order here matters!
# these two have to run first under the "admin" account, since we only check the "validity" of the definitions
test_validDefinitions
test_invalidDefinitions

# this test should run before the others, where the account used is given more priviledges
#test_noAccessPerDefault 

# these two are dependent on each other, because first one is create, second one is update
test_shouldDeployEmpireCnsWithValidRbac
test_shouldUpdateEmpireCnsWithAdditionalRbac