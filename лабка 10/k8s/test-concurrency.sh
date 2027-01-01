#!/usr/bin/env bash
set -euo pipefail

NAMESPACE="riot-lab9"
PORTS=(5002 5003 5010)
PFS=()
WORKDIR=$(mktemp -d)
EVENT_ID=""
VENUE_ID=""
PARTICIPANTS=()

primary_pod() {
    kubectl get cluster riot-db -n "$NAMESPACE" \
        -o jsonpath='{.status.currentPrimary}'
}

psql_query() {
    local primary
    primary=$(primary_pod)

    kubectl exec -n "$NAMESPACE" "$primary" -c postgres -- \
        psql -X -v ON_ERROR_STOP=1 -A -t -F '|' \
        -U postgres -d riot_db -c "$1"
}

cleanup() {
    trap - EXIT

    echo
    echo "Cleaning up..."

    for pid in "${PFS[@]}"; do
        kill "$pid" 2>/dev/null || true
        wait "$pid" 2>/dev/null || true
    done

    if [[ -n "$EVENT_ID" && -n "$VENUE_ID" ]]; then
        psql_query "
            DELETE FROM \"Events\"
            WHERE \"Id\" = $EVENT_ID;

            DELETE FROM \"Participants\"
            WHERE \"Id\" IN (
                ${PARTICIPANTS[0]},
                ${PARTICIPANTS[1]},
                ${PARTICIPANTS[2]}
            );

            DELETE FROM \"Venues\"
            WHERE \"Id\" = $VENUE_ID;
        " >/dev/null || echo "WARNING: Database cleanup failed."
    fi

    rm -rf "$WORKDIR"
}

trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

echo "=== Kubernetes concurrency test ==="

# 1. Find three running and ready server Pods.
mapfile -t PODS < <(
    kubectl get pods -n "$NAMESPACE" \
        -l app=riot-server \
        --field-selector=status.phase=Running \
        -o jsonpath='{range .items[*]}{.metadata.name}{"\n"}{end}'
)

if (( ${#PODS[@]} != 3 )); then
    echo "ERROR: Expected exactly 3 running server Pods."
    exit 1
fi

for pod in "${PODS[@]}"; do
    kubectl wait -n "$NAMESPACE" \
        --for=condition=Ready "pod/$pod" \
        --timeout=15s >/dev/null
done

printf 'Server Pods:\n'
printf '  %s\n' "${PODS[@]}"

# 2. Create a fresh test event with one seat
#    and three independent participants.
TEST_NAME="k8s-concurrency-$(date +%s)-$$"

IDS=$(psql_query "
    WITH venue AS (
        INSERT INTO \"Venues\" (\"Name\", \"Address\")
        VALUES ('$TEST_NAME', 'Lab 9')
        RETURNING \"Id\"
    ),
    participants AS (
        INSERT INTO \"Participants\" (\"Name\", \"Email\")
        VALUES
            ('$TEST_NAME-p1', '$TEST_NAME-p1@example.invalid'),
            ('$TEST_NAME-p2', '$TEST_NAME-p2@example.invalid'),
            ('$TEST_NAME-p3', '$TEST_NAME-p3@example.invalid')
        RETURNING \"Id\", \"Name\"
    ),
    event AS (
        INSERT INTO \"Events\" (
            \"Name\", \"Description\", \"Date\", \"VenueId\",
            \"ParticipantCount\", \"RegistrationCount\"
        )
        SELECT
            '$TEST_NAME', 'Three-Pod concurrency test',
            NOW() + INTERVAL '1 day', \"Id\", 1, 0
        FROM venue
        RETURNING \"Id\", \"VenueId\"
    )
    SELECT
        event.\"Id\",
        event.\"VenueId\",
        MAX(participants.\"Id\") FILTER (
            WHERE participants.\"Name\" = '$TEST_NAME-p1'
        ),
        MAX(participants.\"Id\") FILTER (
            WHERE participants.\"Name\" = '$TEST_NAME-p2'
        ),
        MAX(participants.\"Id\") FILTER (
            WHERE participants.\"Name\" = '$TEST_NAME-p3'
        )
    FROM event CROSS JOIN participants
    GROUP BY event.\"Id\", event.\"VenueId\";
")

IFS='|' read -r EVENT_ID VENUE_ID P1 P2 P3 <<< "$IDS"
PARTICIPANTS=("$P1" "$P2" "$P3")

echo "Created Event: $EVENT_ID (capacity: 1)"
echo "Participants: ${PARTICIPANTS[*]}"

# 3. Automatically forward three local ports
#    to three different server Pods.
for i in 0 1 2; do
    port=${PORTS[$i]}
    pod=${PODS[$i]}

    kubectl port-forward -n "$NAMESPACE" \
        "pod/$pod" "$port:8080" \
        >"$WORKDIR/pf-$port.log" 2>&1 &

    PFS+=("$!")

    echo "Forwarding localhost:$port -> $pod"
done

# 4. Wait for all three tunnels to become ready.
for i in 0 1 2; do
    port=${PORTS[$i]}
    ready=false

    for attempt in {1..30}; do
        if ! kill -0 "${PFS[$i]}" 2>/dev/null; then
            break
        fi

        if curl -fsS --max-time 2 \
            "http://127.0.0.1:$port/" \
            >/dev/null 2>&1; then
            ready=true
            break
        fi

        sleep 0.3
    done

    if [[ "$ready" != true ]]; then
        echo "ERROR: Port-forward $port is not ready."
        cat "$WORKDIR/pf-$port.log"
        exit 1
    fi
done

echo
echo "All three connections are ready."
echo "Sending three concurrent registrations..."

# 5. Send one registration to each Pod simultaneously.
REQUEST_PIDS=()

for i in 0 1 2; do
    port=${PORTS[$i]}
    participant=${PARTICIPANTS[$i]}

    curl -sS --max-time 30 \
        -o "$WORKDIR/response-$i.json" \
        -w '%{http_code}' \
        -X POST "http://127.0.0.1:$port/api/registrations" \
        -H "Content-Type: application/json" \
        -H "X-Client-Name: K8s-Pod-$((i+1))" \
        -d "{\"eventId\":$EVENT_ID,\"participantId\":$participant}" \
        > "$WORKDIR/status-$i" &

    REQUEST_PIDS+=("$!")
done

for pid in "${REQUEST_PIDS[@]}"; do
    wait "$pid"
done

echo
echo "=== HTTP results ==="

SUCCESS=0
CONFLICT=0

for i in 0 1 2; do
    status=$(cat "$WORKDIR/status-$i")

    echo "Pod $((i+1)): HTTP $status"
    cat "$WORKDIR/response-$i.json"
    echo

    case "$status" in
        201) ((SUCCESS+=1)) ;;
        409) ((CONFLICT+=1)) ;;
    esac
done

# 6. Verify actual database state.
echo
echo "=== PostgreSQL verification ==="

STATE=$(psql_query "
    SELECT
        e.\"ParticipantCount\",
        e.\"RegistrationCount\",
        (
            SELECT COUNT(*)
            FROM \"Registrations\" r
            WHERE r.\"EventId\" = e.\"Id\"
        )
    FROM \"Events\" e
    WHERE e.\"Id\" = $EVENT_ID;
")

echo "Capacity | Counter | Registrations"
echo "$STATE"

if [[ "$SUCCESS" == 1 &&
      "$CONFLICT" == 2 &&
      "$STATE" == "1|1|1" ]]; then
    echo
    echo "PASS: Exactly one participant registered."
    echo "PASS: Two requests rejected with HTTP 409."
    echo "PASS: Database capacity was not exceeded."
else
    echo
    echo "FAIL: Unexpected concurrency result."
    exit 1
fi

echo
echo "=== TEST PASSED ==="
