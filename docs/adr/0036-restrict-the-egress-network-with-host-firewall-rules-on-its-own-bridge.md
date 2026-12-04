# ADR-0036: Restrict the egress network with host firewall rules that match only its own bridge

- Status: Accepted
- Date: 2026-12-02
- Deciders: Gihed Annabi
- Supersedes: ADR-0028 (in part: Parking Tracker has no host firewall rules of its own)

## Context

The jobs host, and from S6 pull request 9 the shadow job, download the upstream parking and roadworks data over HTTPS,
so they need an outbound network. Until now `egress` was a plain bridge network that Compose created
(`parking-tracker_egress`). A container on a plain bridge reaches the host, every port that another application
publishes on it (RaidManager's three environments, Delivery Atlas, the website), the other Docker networks and the
cloud metadata address. Docker-published ports bypass `ufw`, so the host firewall does not stop that traffic. Until
S6 pull request 6 nothing was sent on the network; pull request 7 is the first change that does, from a host that parses
data it does not control. The server is shared and restarts daily.

Compose names the Linux bridge of such a network `br-<12 hex of the network ID>`: random, and new each time the network
is recreated, so no rule can name it ahead of time. Changing `driver_opts` on a Compose-created network depends on how
the server's Compose version treats a changed network (reuse silently, recreate, or fail with active endpoints).

All upstream URLs are `https://` on port 443 (`data.mobility.brussels`, `api.mobility.brussels`,
`ows.parking.brussels`, `www.bruxelles.be`), and each sends its full certificate chain, so no other port is needed. The
dead-man service of the refresh jobs is a public HTTPS URL on port 443 as well.

Options considered:

1. Firewall rules of our own that match only a fixed bridge of our own, on a network that `provision.sh` creates.
1. An outbound proxy container with a hostname allow-list.
1. Compose `driver_opts` on a Compose-created network, with a fixed bridge name.
1. Accept the exposure.

## Decision

We restrict the network with host firewall rules that match only its own bridge (option 1).

- `provision.sh` creates the Docker network `parking-tracker-egress` on the Linux bridge `pt-egress`, without IPv6, and
  refuses an existing network with other settings. `compose.yaml` declares it `external: true`; Compose never creates,
  changes or removes it, and `pt_compose_check.py` accepts only that external network for `egress`, so a release cannot
  create an outbound network of its own.
- `pt-egress-firewall` (installed by root's provisioning, never replaced by a deployment) owns three chains and three
  jumps, each jump the first rule of its chain, once, and each matching only `-i pt-egress`:
  - `raw PREROUTING` to `PT-EGRESS-LOCAL`: drops every packet addressed to the host itself (`LOCAL`, `BROADCAST`,
    `MULTICAST`). The raw table runs before Docker's DNAT, so this covers the host's public address, every bridge
    gateway, `docker0` and every published port without detecting any address. `ufw` never touches the raw table.
  - `filter DOCKER-USER` to `PT-EGRESS`: replies return; DNS (UDP and TCP 53) returns only to the non-loopback IPv4
    resolvers read from `resolv.conf` and Docker's `daemon.json` on every run; the IANA special-purpose IPv4 ranges
    and every Docker subnet found at apply time are dropped; TCP 443 returns; everything else is dropped, logged at
    most 5 times a minute with the prefix `pt-egress-drop:` and a space.
  - `ip6tables raw PREROUTING` drops all IPv6 from the bridge.
- The chains only drop or return, never accept, so a rule that another application keeps further down `DOCKER-USER`
  still applies to Parking Tracker's traffic.
- `parking-tracker-egress-firewall.service` runs `apply` at boot after Docker and whenever Docker starts
  (`WantedBy=docker.service`); `parking-tracker-egress-firewall.timer` runs it every 5 minutes, which puts the rules
  back after anything rewrote the chains. `apply` replaces a chain's content in one `iptables-restore --noflush` and
  inserts the new jump before deleting older copies, so the bridge is never without the filter.
  `Requisite=docker.service` keeps the timer from starting a Docker that was stopped on purpose.
- When `apply` fails, for any reason, the unit disconnects every container still attached to `parking-tracker-egress`
  (`docker network disconnect -f`), logs why and exits non-zero: it fails closed.
- `check` verifies more than the existence of the chains: the full content of `PT-EGRESS-LOCAL` and `PT-EGRESS-DROP`,
  the reply rule, the TCP 443 rule, the final drop and every fixed range in `PT-EGRESS`, so an emptied chain fails. It
  and `apply` also assert that `FORWARD` reaches `DOCKER-USER` before any `ufw-*` chain, because a `ufw` chain that
  comes first can accept the traffic before these rules see it.
- With no non-loopback IPv4 resolver, `apply` and `check` warn on standard error and succeed; DNS from the bridge then
  fails. A resolver change takes effect at the next timer run, within 5 minutes. A kernel without IPv6, or without the
  `ip6tables` raw table, skips the IPv6 drop with a notice.
- `pt-deploy-root deploy` refuses (exit 2) unless `pt-egress-firewall check` passes. `rollback` and the fall-back are
  not
  gated: recovery comes first.
- No `enable_icc=false` option on the network: it can make Docker load `br_netfilter`, which changes bridged traffic
  host-wide for the other applications.
- Each refresh job gets its own dead-man file, `deadman_refresh_region_url` and `deadman_refresh_roadworks_url`, in
  place of `deadman_refresh_url`.

The residual risk is accepted: a compromised jobs container can still send HTTPS to any public address
(exfiltration).

## Consequences

### Positive

- A container on the egress network cannot reach the host, the other applications or private ranges; the rules never
  touch other traffic on the shared server.
- The gate is fail-closed: no release starts the jobs host on an unfiltered bridge.
- No address to detect or maintain: the rules match the bridge name, and the host addresses are matched by type.

### Negative

- Parking Tracker now has host firewall rules on a shared server, which ADR-0028 ruled out; they match only
  `pt-egress`, and `remove` deletes exactly three jumps and three chains.
- A 5-minute timer and a `docker.service` wants link are added to the server.
- Any public HTTPS address stays reachable from the jobs host; a hostname allow-list needs an outbound proxy.
- Boot window, accepted: between Docker restarting the jobs container and the unit finishing (seconds), the bridge is
  unfiltered. The jobs host runs no upstream call at start-up; its refreshes are scheduled by cron expressions.
- The deploy gate fails closed only for new releases. A release that already runs keeps running when the rules
  disappear, until the next timer run puts them back (at most 5 minutes).
- A rollback to a release from before this change (the one of S6 pull request 6) makes Compose recreate
  `parking-tracker_egress`, and the jobs host runs on that unfiltered network; that release sends no upstream request,
  and the rollback is acceptable only while it stays that way.
- An `iptables` rewrite by another tool can leave the bridge unfiltered for up to 5 minutes, and deployments are refused
  in that window.
- With Docker's nftables firewall backend `DOCKER-USER` does not exist: `apply` fails loudly, changes nothing and
  deployments are refused until the rules are ported.

## Alternatives considered

- **An outbound proxy with a hostname allow-list (option 2)** - rejected. It is stronger against exfiltration, but needs
  memory that the 1 GB budget does not have, and one more image to patch.
- **`driver_opts` on a Compose-created network (option 3)** - rejected. The result depends on the Compose version, and
  a release could reshape the network.
- **Accept the exposure (option 4)** - rejected. The jobs host parses data from outside and shares a server with
  other applications.
