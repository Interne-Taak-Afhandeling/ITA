# Test scenarios: issue #638, afdeling/groep authorization on all contactverzoek actions

Branch: `fix/enforce-afdeling-groep-authorization`

These scenarios check that every backend action on a contactverzoek uses the same rule as opening the contactverzoek. That rule lives in `ContactverzoekAutorisatieGuardService`.

A user **has access** if they:
1. are a functioneel beheerder, **or**
2. are **directly** assigned to the interne taak as an active medewerker (via Entra email, manually entered email or Objectregister id), **or**
3. are a member of an afdeling or groep listed in the taak's `ToegewezenAanActoren`. Names are compared ignoring case and leading/trailing spaces.

In all other cases the user gets **403** with `"Je hebt geen toegang tot dit contactverzoek."` (or `"... tot deze afdeling of groep."` for the worklist).

---

## 1. Test data and users

### Users

| Code | User | Objectregister |
|---|---|---|
| **A** | Medewerker | Member of afdeling **Afd-A** |
| **B** | Medewerker | Member of afdeling **Afd-B** |
| **G** | Medewerker | Member of groep **Groep-G**, no afdeling |
| **FB** | Functioneel beheerder | Member of nothing |
| **X** | Logged-in medewerker | **Not** in the Objectregister |
| **D** | Medewerker | **Two** medewerker records with the same identificatie |

### Contactverzoeken (interne taken)

| Code | Assigned to | Status |
|---|---|---|
| **CV-A** | Afd-A | open |
| **CV-B** | Afd-B | open |
| **CV-G** | Groep-G | open |
| **CV-AB** | Afd-A **and** Afd-B | open |
| **CV-M** | Only medewerker B (direct, active), no afdeling or groep | open |
| **CV-M-inactive** | Only medewerker B, `indicatieActief = false` | open |
| **CV-empty** | No afdeling, groep or medewerker | open |
| **CV-A-closed** | Afd-A | closed (verwerkt) |

For each contactverzoek, write down the **internetaak UUID** and the **UUID of the aanleidinggevend klantcontact**. Medewerker A can't get another contactverzoek's UUIDs through the UI. In practice they leak through things like a shared link, and that is exactly what these tests simulate.

---

## 2. Quick matrix (main scenarios)

Expected result per user for **every** endpoint in section 3:

| Contactverzoek | A | B | G | FB | X |
|---|---|---|---|---|---|
| CV-A | ✅ | ⛔ 403 | ⛔ 403 | ✅ | ⛔ 403 |
| CV-B | ⛔ 403 | ✅ | ⛔ 403 | ✅ | ⛔ 403 |
| CV-G | ⛔ 403 | ⛔ 403 | ✅ | ✅ | ⛔ 403 |
| CV-AB | ✅ | ✅ | ⛔ 403 | ✅ | ⛔ 403 |
| CV-M | ⛔ 403 | ✅ (direct) | ⛔ 403 | ✅ | ⛔ 403 |
| CV-M-inactive | ⛔ 403 | ⛔ 403 | ⛔ 403 | ✅ | ⛔ 403 |
| CV-empty | ⛔ 403 | ⛔ 403 | ⛔ 403 | ✅ | ⛔ 403 |

✅ means "not blocked by authorization". The endpoint may still return another status for a functional reason, such as 400 or 422. That is not a failure.

---

## 3. Scenarios per endpoint

For each endpoint, run at least these scenarios:
- **Deny**: B on CV-A (A on CV-B works too)
- **Allow**: A on CV-A
- **Beheerder**: FB on CV-B
- **Unknown user**: X on CV-A

On a 403, also check that there is **no side effect** (see the "Side-effect check" column).

| # | Endpoint | Request | Side-effect check on 403 |
|---|---|---|---|
| E1 | `GET api/internetaken/{id}` (open, existing behaviour) | — | n/a (read only) |
| E2 | `GET api/internetaken/{internetaakId}/logboek` | — | No logboek entries in the response |
| E3 | `POST api/internetaken/{internetaakId}/notitie` | `{ "notitie": "test 638" }` | No new notitie in CV-A's logboek |
| E4 | `POST api/internetaken/{internetaakId}/aan-mij-toewijzen` | — | CV-A's `ToegewezenAanActoren` is unchanged and B was **not** added |
| E5 | `POST api/internetaken/{id}/forward` | Forward to Afd-B or to a medewerker | CV-A is still with Afd-A and there is no "forwarded" logboek entry |
| E6 | `POST api/internetaken/close-with-klantcontact` | `{ interneTaakId, aanleidinggevendKlantcontactUuid, ... }` | CV-A is **not** closed and there is no new klantcontact |
| E7 | `POST api/klantcontacten/add-klantcontact` | `{ interneTaakId, aanleidinggevendKlantcontactUuid, ... }` | No new klantcontact in the chain |
| E8 | `POST api/internetaken/koppel-zaak` | `{ internetaakId, zaakIdentificatie, aanleidinggevendKlantcontactUuid }` | No zaak linked to the klantcontact |
| E9 | `GET api/klantcontacten/{klantcontactId}/klantcontacten` (chain) | Klantcontact UUID of CV-A | No klantcontacten in the response |
| E10 | `GET api/internetaken/afdelingen-groepen?naamActor=...` (worklist) | See section 4 | No taken in the response |

### Extra checks per endpoint

- **E4 aan-mij-toewijzen**: A assigns CV-A to themselves (200). Afterwards A can still fetch CV-A with 200: A is now directly assigned and is also in Afd-A.
- **E5 forward**: A forwards CV-A to Afd-B (200). Afterwards:
  - A gets **403** on CV-A, unless A is also directly assigned.
  - B gets **200** on CV-A.
  - This checks that each request uses the current assignment.
- **E6 and E7, order of checks**: B sends an **unrelated** klantcontact for CV-A. Expect **403**, not 422: authorization is checked first. A sends an unrelated klantcontact for CV-A. Expect **422** with `INTERNETAAK_KLANTCONTACT_NIET_GERELATEERD`.
- **E8 koppel-zaak**:
  - B with an invalid `internetaakId` (not a UUID): expect **400**. This check runs before authorization and leaks no information.
  - B on CV-A-closed: expect **403**, not "already closed". Authorization runs before `GuardAgainstVerwerktAsync`.
  - A on CV-A-closed: expect the existing "already closed" error.
- **E9 chain**: the klantcontact led to several interne taken, for example CV-A and CV-B. Both A and B get 200, because access to one of the taken is enough. A klantcontact **without** an interne taak gives 403 to everyone except FB.

---

## 4. Worklist per afdeling/groep (`afdelingen-groepen`)

| # | User | `naamActor` | Expected |
|---|---|---|---|
| W1 | A | `Afd-A` | 200 with Afd-A's taken |
| W2 | A | `Afd-B` | **403** |
| W3 | A | `afd-a` (different case) | 200 |
| W4 | A | `"  Afd-A  "` (spaces) | 200 |
| W5 | A | empty or missing | **403**. Check this doesn't become a 500 through model validation. |
| W6 | A | Name that doesn't exist | **403** |
| W7 | G | `Groep-G` | 200 |
| W8 | FB | `Afd-B` | 200 |
| W9 | X | `Afd-A` | **403** |

---

## 5. Edge cases of the authorization rule

| # | Scenario | Expected |
|---|---|---|
| R1 | Direct assignment via an **Entra email** equal to `user.Email` | Access |
| R2 | Direct assignment via a **manually entered email** equal to `user.Email` | Access |
| R3 | Direct assignment via an **Objectregister id** equal to `user.ObjectregisterMedewerkerId` | Access |
| R4 | Direct assignment where the email differs only in case or spaces | Access |
| R5 | Direct assignment with `indicatieActief = false` | 403 |
| R6 | Medewerker actor with a non-matching `codeRegister` or `codeSoortObjectId`, but the same email | 403. The email alone is not enough. |
| R7 | Actor with `codeObjecttype` afdeling but an empty `naam` | Ignored, so 403 if there is nothing else |
| R8 | User is in the Objectregister but has no afdelingen or groepen (`null`) | 403, not 500 |
| R9 | User **X**, not in the Objectregister | 403, not 500. The log has a "Geen medewerker gevonden" warning. |
| R10 | User **D**, with multiple medewerker records | **409 Conflict** (`ConflictException`), not 500 |
| R11 | An interne taak UUID that doesn't exist | The existing not-found behaviour (404). Check that FB and other users get the same and that there is no 500. |
| R12 | Not logged in (no session) | 401 on all endpoints (unchanged) |

---

## 6. Regression (must keep working)

1. A opens CV-A in the UI and does, in a row: add notitie → assign to me → link zaak → add klantcontact → close with klantcontact. Everything succeeds.
2. FB does the same on CV-B.
3. B opens CV-M (directly assigned to B only) in "Mijn contactverzoeken" and can perform all actions.
4. The "Alle contactverzoeken" worklist shows A only A's own afdelingen and groepen. Picking an afdeling or groep shows no 403 message.
5. Forwarding to a groep mailbox still works (see `ContactverzoekDoorsturenGroepsmailboxScenarios`).

---

## 7. Suggested automated tests

### Unit tests (`InterneTaakAfhandeling.UnitTest/Guards/`)

Direct assignment is already covered in `ContactverzoekAutorisatieGuardServiceDirecteToewijzingTests`. Still needed:
- **Membership**: afdeling/groep overlap, no overlap, case and space differences, taak without afdeling/groep, FB short-circuit (no API calls are made).
- **Objectregister**: 0 medewerkers (403), more than 1 medewerker (409), `Afdelingen` or `Groepen` is `null`.
- **`GuardAgainstGeenLidVanAfdelingOfGroepVoorKlantcontactAsync`**:
  - First taak denied and second allowed: no exception.
  - All taken denied: 403.
  - No taken: 403.
  - Invalid UUID in `LeiddeTotInterneTaken`: skipped.
- **`GuardAgainstGeenToegangTotAfdelingOfGroepAsync`**: empty or whitespace name, name of an own afdeling, name of another afdeling, FB.

### Controller tests

For each controller, check that when the guard throws a `GeenToegangException`:
- the service that writes (logboek, internetaak or klantcontact) is **not** called;
- the result is 403.

### E2E (Playwright, `InterneTaakAfhandeling.EndToEndTest/Contactverzoek/ContactverzoekAfdelingAutorisatieScenarios.cs`)

Implemented. The tests call the API directly with the session of a non-admin medewerker and use the UUIDs of a contactverzoek that belongs to another afdeling.

| Covered | Scenarios |
|---|---|
| 403 for another afdeling, with side-effect checks | E1–E10, W2, the 403-before-422 order (E6) |
| 403 for a contactverzoek without assignment | CV-empty |
| 403 for a user not in the Objectregister | R9 |
| Beheerder keeps access | FB on CV-B, W8 |

Configuration: `TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_USERNAME` and `TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_PASSWORD` (a user without the functioneel beheerder role). `TEST_NON_BEHEERDER_MEDEWERKER_TOTP_SECRET` is optional; without it the user logs in through the Keycloak form. `TEST_NON_BEHEERDER_MEDEWERKER_VREEMDE_AFDELING` defaults to `Burgerzaken_ibz`. Without the medewerker settings these tests report Inconclusive.

The "allowed" scenarios for a non-admin medewerker (own afdeling, groep, direct assignment, W1/W3/W4/W7) are **not** covered by E2E. They were tested manually on the deployed branch, and the rule behind them is covered by the unit tests.

### Result on the deployed branch (2026-12-02)

14/14 E2E tests passed. Before the branch was deployed, the same 12 medewerker tests failed (200/201, and a 500 when opening a contactverzoek), which confirms that the fix causes the 403s.

---

## Known issues

- **koppel-zaak**: when the internetaak and klantcontact aren't related, the endpoint returns `NotFound(...)` with `Status = 409` in the body. The HTTP status is then 404, but the body says 409. This existed before, but this branch changed that condition (`!= true`). Decide which result is intended and make the two consistent.
