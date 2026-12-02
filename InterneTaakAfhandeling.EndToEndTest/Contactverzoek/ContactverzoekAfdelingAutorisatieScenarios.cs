using EndToEndTest.Common.Infrastructure;
using InterneTaakAfhandeling.EndToEndTest.Infrastructure;
using Microsoft.Playwright;

namespace InterneTaakAfhandeling.EndToEndTest.Contactverzoek
{
    /// <summary>
    /// Issue #638: every backend action on a contactverzoek must enforce the afdeling/groep authorization,
    /// not just opening it. These tests call the API directly (as an attacker with a valid session would),
    /// using UUIDs of a contactverzoek that belongs to another afdeling.
    /// <para>
    /// The default E2E user is a functioneel beheerder and bypasses the check, so the 403 scenarios need a
    /// second, non-admin medewerker. Configure it with these TestSettings (user secrets or environment):
    /// <list type="bullet">
    /// <item><c>TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_USERNAME</c> – a user WITHOUT the functioneel beheerder role. It may be a user
    /// that is not in the objectenregister at all; such a user must also get 403 everywhere.</item>
    /// <item><c>TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_PASSWORD</c></item>
    /// <item><c>TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_TOTP_SECRET</c> – optional. When set, the user logs in via Azure AD (ICATT button);
    /// otherwise via the local Keycloak username/password form.</item>
    /// <item><c>TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_VREEMDE_AFDELING</c> – optional. Afdeling the medewerker is NOT a member of
    /// (defaults to <c>Burgerzaken_ibz</c>)</item>
    /// </list>
    /// Without this configuration the medewerker scenarios are reported as Inconclusive; the Beheerder scenarios always run.
    /// </para>
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class ContactverzoekAfdelingAutorisatieScenarios : ITAPlaywrightTest
    {
        private const string DefaultVreemdeAfdeling = "Burgerzaken_ibz";

        // The medewerker logs in once per test run (an Azure AD login costs a fresh TOTP code) and the
        // session is kept in memory, never written to disk.
        private static readonly SemaphoreSlim s_medewerkerLoginLock = new(1, 1);
        private static MedewerkerSessie? s_medewerker;
        private static UniqueOtpHelper? s_medewerkerOtpHelper;

        private sealed record TestContactverzoek(Guid ContactmomentUuid, Guid InternetaakUuid, string InternetaakNummer);

        private sealed record MedewerkerSessie(string StorageState);

        private sealed record MeResponse(bool HasFunctioneelBeheerderAccess, bool IsLoggedIn);

        private static string VreemdeAfdeling =>
            Configuration["TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_VREEMDE_AFDELING"] is { Length: > 0 } naam ? naam : DefaultVreemdeAfdeling;

        // ───────────────────────────── Medewerker van een andere afdeling: 403 ─────────────────────────────

        [TestMethod("#638 Medewerker van andere afdeling kan contactverzoek niet openen")]
        public async Task AndereAfdeling_Openen_GeeftGeenToegang()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);

            await Step("GET api/internetaken/{nummer} as medewerker of another afdeling");
            var response = await api.GetAsync($"/api/internetaken/{cv.InternetaakNummer}");

            await AssertGeenToegangAsync(response, "openen");
        }

        [TestMethod("#638 Medewerker van andere afdeling kan logboek niet lezen")]
        public async Task AndereAfdeling_Logboek_GeeftGeenToegang()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);

            await Step("GET api/internetaken/{id}/logboek as medewerker of another afdeling");
            var response = await api.GetAsync($"/api/internetaken/{cv.InternetaakUuid}/logboek");

            await AssertGeenToegangAsync(response, "logboek");
        }

        [TestMethod("#638 Medewerker van andere afdeling kan geen notitie toevoegen")]
        public async Task AndereAfdeling_Notitie_GeeftGeenToegang_EnGeenNotitie()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);
            var notitie = UniekeTekst("notitie");

            await Step("POST api/internetaken/{id}/notitie as medewerker of another afdeling");
            var response = await api.PostAsync($"/api/internetaken/{cv.InternetaakUuid}/notitie", new()
            {
                DataObject = new { notitie }
            });

            await AssertGeenToegangAsync(response, "notitie");

            await Step("Verify (as beheerder) the notitie was not added to the logboek");
            var logboek = await Context.APIRequest.GetAsync($"/api/internetaken/{cv.InternetaakUuid}/logboek");
            Assert.AreEqual(200, logboek.Status, "Beheerder should be able to read the logboek");
            StringAssert.DoesNotMatch(await logboek.TextAsync(), new System.Text.RegularExpressions.Regex(notitie),
                "The rejected notitie must not appear in the logboek");
        }

        [TestMethod("#638 Medewerker van andere afdeling kan contactverzoek niet aan zichzelf toewijzen")]
        public async Task AndereAfdeling_AanMijToewijzen_GeeftGeenToegang_EnToewijzingOngewijzigd()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);
            var actorenVooraf = await GetToegewezenActorUuidsAsync(cv);

            await Step("POST api/internetaken/{id}/aan-mij-toewijzen as medewerker of another afdeling");
            var response = await api.PostAsync($"/api/internetaken/{cv.InternetaakUuid}/aan-mij-toewijzen");

            await AssertGeenToegangAsync(response, "aan-mij-toewijzen");
            await AssertContactverzoekOngewijzigdAsync(cv, actorenVooraf);
        }

        [TestMethod("#638 Medewerker van andere afdeling kan contactverzoek niet doorsturen")]
        public async Task AndereAfdeling_Doorsturen_GeeftGeenToegang_EnToewijzingOngewijzigd()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);
            var actorenVooraf = await GetToegewezenActorUuidsAsync(cv);

            await Step("POST api/internetaken/{id}/forward as medewerker of another afdeling");
            var response = await api.PostAsync($"/api/internetaken/{cv.InternetaakUuid}/forward", new()
            {
                DataObject = new
                {
                    afdeling = VreemdeAfdeling,
                    interneNotitie = UniekeTekst("doorsturen")
                }
            });

            await AssertGeenToegangAsync(response, "forward");
            await AssertContactverzoekOngewijzigdAsync(cv, actorenVooraf);
        }

        [TestMethod("#638 Medewerker van andere afdeling kan contactverzoek niet afsluiten")]
        public async Task AndereAfdeling_AfsluitenMetKlantcontact_GeeftGeenToegang_EnNietAfgesloten()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);
            var actorenVooraf = await GetToegewezenActorUuidsAsync(cv);

            await Step("POST api/internetaken/close-with-klantcontact as medewerker of another afdeling");
            var response = await api.PostAsync("/api/internetaken/close-with-klantcontact", new()
            {
                DataObject = KlantcontactBody(cv.InternetaakUuid, cv.ContactmomentUuid, UniekeTekst("afsluiten"))
            });

            await AssertGeenToegangAsync(response, "close-with-klantcontact");
            await AssertContactverzoekOngewijzigdAsync(cv, actorenVooraf);
        }

        [TestMethod("#638 Afsluiten met niet-gerelateerd klantcontact door andere afdeling geeft 403, niet 422")]
        public async Task AndereAfdeling_AfsluitenMetNietGerelateerdKlantcontact_AutorisatieGaatVoor()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);
            var anderCv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);

            await Step("POST close-with-klantcontact with a klantcontact that belongs to another contactverzoek");
            var response = await api.PostAsync("/api/internetaken/close-with-klantcontact", new()
            {
                DataObject = KlantcontactBody(cv.InternetaakUuid, anderCv.ContactmomentUuid, UniekeTekst("afsluiten"))
            });

            // The authorization check must run before the relation check, so no information leaks via a 422.
            await AssertGeenToegangAsync(response, "close-with-klantcontact (niet gerelateerd)");
        }

        [TestMethod("#638 Medewerker van andere afdeling kan geen klantcontact toevoegen")]
        public async Task AndereAfdeling_KlantcontactToevoegen_GeeftGeenToegang_EnGeenKlantcontact()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);
            var actorenVooraf = await GetToegewezenActorUuidsAsync(cv);
            var inhoud = UniekeTekst("klantcontact");

            await Step("POST api/klantcontacten/add-klantcontact as medewerker of another afdeling");
            var response = await api.PostAsync("/api/klantcontacten/add-klantcontact", new()
            {
                DataObject = KlantcontactBody(cv.InternetaakUuid, cv.ContactmomentUuid, inhoud)
            });

            await AssertGeenToegangAsync(response, "add-klantcontact");
            await AssertContactverzoekOngewijzigdAsync(cv, actorenVooraf);

            await Step("Verify (as beheerder) no klantcontact was added to the chain");
            var keten = await Context.APIRequest.GetAsync($"/api/klantcontacten/{cv.ContactmomentUuid}/klantcontacten");
            Assert.AreEqual(200, keten.Status, "Beheerder should be able to read the klantcontact chain");
            Assert.IsFalse((await keten.TextAsync()).Contains(inhoud),
                "The rejected klantcontact must not appear in the chain");
        }

        [TestMethod("#638 Medewerker van andere afdeling kan geen zaak koppelen")]
        public async Task AndereAfdeling_ZaakKoppelen_GeeftGeenToegang_EnGeenZaak()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);

            await Step("POST api/internetaken/koppel-zaak as medewerker of another afdeling");
            var response = await api.PostAsync("/api/internetaken/koppel-zaak", new()
            {
                DataObject = new
                {
                    zaakIdentificatie = TestDataConstants.Zaken.TestZaakIdentificatie,
                    aanleidinggevendKlantcontactUuid = cv.ContactmomentUuid,
                    internetaakId = cv.InternetaakUuid.ToString()
                }
            });

            await AssertGeenToegangAsync(response, "koppel-zaak");

            await Step("Verify no zaak was linked to the klantcontact");
            var zaak = await TestDataHelper.GetZaakIdentificatieFromContactverzoek(cv.ContactmomentUuid);
            Assert.IsNull(zaak, "The rejected koppel-zaak must not link a zaak");
        }

        [TestMethod("#638 Medewerker van andere afdeling kan klantcontact-keten niet lezen")]
        public async Task AndereAfdeling_KlantcontactKeten_GeeftGeenToegang()
        {
            var api = await MedewerkerApiAsync();
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);

            await Step("GET api/klantcontacten/{id}/klantcontacten as medewerker of another afdeling");
            var response = await api.GetAsync($"/api/klantcontacten/{cv.ContactmomentUuid}/klantcontacten");

            await AssertGeenToegangAsync(response, "klantcontact-keten");
        }

        [TestMethod("#638 Medewerker kan werklijst van andere afdeling niet ophalen")]
        public async Task AndereAfdeling_Werklijst_GeeftGeenToegang()
        {
            var api = await MedewerkerApiAsync();

            await Step("GET api/internetaken/afdelingen-groepen?naamActor=<other afdeling>");
            var response = await api.GetAsync("/api/internetaken/afdelingen-groepen", new()
            {
                Params = new Dictionary<string, object> { ["naamActor"] = VreemdeAfdeling }
            });

            await AssertGeenToegangAsync(response, "afdelingen-groepen");
        }

        [TestMethod("#638 Contactverzoek zonder afdeling, groep of medewerker is niet toegankelijk voor medewerker")]
        public async Task ZonderToewijzing_Logboek_GeeftGeenToegang()
        {
            var api = await MedewerkerApiAsync();

            await Step("Create contactverzoek without any afdeling/groep/medewerker assignment");
            var (contactmomentUuid, nummer) = await TestDataHelper.CreateContactverzoekWithNoAssignments(UniekOnderwerp());
            var cv = await RegisterAndResolveAsync(contactmomentUuid, nummer);

            await Step("GET api/internetaken/{id}/logboek as medewerker");
            var response = await api.GetAsync($"/api/internetaken/{cv.InternetaakUuid}/logboek");

            await AssertGeenToegangAsync(response, "logboek (geen toewijzing)");
        }

        // ───────────────────────────── Functioneel beheerder: altijd toegang ─────────────────────────────

        [TestMethod("#638 Functioneel beheerder heeft toegang tot contactverzoek van elke afdeling")]
        public async Task Beheerder_ContactverzoekAndereAfdeling_IsToegestaan()
        {
            var cv = await CreateContactverzoekVoorAfdelingAsync(VreemdeAfdeling);
            var api = Context.APIRequest;

            await Step("GET api/internetaken/{nummer} as beheerder");
            await AssertToegestaanAsync(await api.GetAsync($"/api/internetaken/{cv.InternetaakNummer}"), "openen");

            await Step("GET api/internetaken/{id}/logboek as beheerder");
            await AssertToegestaanAsync(await api.GetAsync($"/api/internetaken/{cv.InternetaakUuid}/logboek"), "logboek");

            await Step("GET api/klantcontacten/{id}/klantcontacten as beheerder");
            await AssertToegestaanAsync(await api.GetAsync($"/api/klantcontacten/{cv.ContactmomentUuid}/klantcontacten"), "klantcontact-keten");

            await Step("POST api/internetaken/{id}/notitie as beheerder");
            await AssertToegestaanAsync(await api.PostAsync($"/api/internetaken/{cv.InternetaakUuid}/notitie", new()
            {
                DataObject = new { notitie = UniekeTekst("notitie") }
            }), "notitie");
        }

        [TestMethod("#638 Functioneel beheerder kan werklijst van elke afdeling ophalen")]
        public async Task Beheerder_WerklijstAndereAfdeling_IsToegestaan()
        {
            await Step("GET api/internetaken/afdelingen-groepen?naamActor=<afdeling> as beheerder");
            var response = await Context.APIRequest.GetAsync("/api/internetaken/afdelingen-groepen", new()
            {
                Params = new Dictionary<string, object> { ["naamActor"] = VreemdeAfdeling }
            });

            await AssertToegestaanAsync(response, "afdelingen-groepen");
        }

        // ───────────────────────────── Helpers ─────────────────────────────

        /// <summary>
        /// Returns an API request context authenticated as the non-admin test medewerker.
        /// Marks the test Inconclusive when that user is not configured.
        /// </summary>
        private async Task<IAPIRequestContext> MedewerkerApiAsync()
        {
            var username = Configuration["TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_USERNAME"];
            var password = Configuration["TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_PASSWORD"];

            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
            {
                Assert.Inconclusive(
                    "Non-admin test medewerker is not configured. Set TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_USERNAME and " +
                    "TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_PASSWORD (and TEST_NON_BEHEERDER_MEDEWERKER_TOTP_SECRET for an Azure AD account).");
            }

            var baseUrl = Configuration["TestSettings:TEST_BASE_URL"] ?? "https://ita.test.icatt.nl";

            await s_medewerkerLoginLock.WaitAsync();
            try
            {
                s_medewerker ??= await LogInMedewerkerAsync(baseUrl, username!, password!);
            }
            finally
            {
                s_medewerkerLoginLock.Release();
            }

            var context = await Browser.NewContextAsync(new()
            {
                BaseURL = baseUrl,
                StorageState = s_medewerker.StorageState
            });
            RegisterCleanup(async () => await context.DisposeAsync());

            return context.APIRequest;
        }

        private async Task<MedewerkerSessie> LogInMedewerkerAsync(string baseUrl, string username, string password)
        {
            await Step("Log in as non-admin medewerker");
            await using var loginContext = await Browser.NewContextAsync(new() { BaseURL = baseUrl });
            var loginPage = await loginContext.NewPageAsync();

            var totpSecret = Configuration["TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_TOTP_SECRET"];
            if (!string.IsNullOrEmpty(totpSecret))
            {
                s_medewerkerOtpHelper ??= new UniqueOtpHelper(totpSecret);
                await new AzureAdLoginHelper(loginPage, username, password, s_medewerkerOtpHelper).LoginAsync();
            }
            else
            {
                await LogInViaKeycloakFormAsync(loginPage, username, password);
            }

            await loginPage.GetByRole(AriaRole.Link, new() { Name = "Uitloggen" })
                .WaitForAsync(new() { Timeout = 30000 });

            var api = loginContext.APIRequest;

            await Step("Verify the medewerker is logged in and is NOT a functioneel beheerder");
            var me = await (await api.GetAsync("/api/me")).JsonAsync<MeResponse>(new() { PropertyNameCaseInsensitive = true });
            Assert.IsNotNull(me, "/api/me should return the logged-in user");
            Assert.IsTrue(me.IsLoggedIn, "The medewerker should be logged in");
            Assert.IsFalse(me.HasFunctioneelBeheerderAccess,
                $"TEST_NON_BEHEERDER_MEDEWERKER_USERNAME '{username}' has the functioneel beheerder role; these tests need a user without it");

            await Step("Verify the medewerker is not a member of the 'other' afdeling");
            // A medewerker that is not in the objectenregister belongs to no afdeling/groep. This endpoint then fails
            // (it is not part of #638), and the medewerker must get 403 on every contactverzoek action.
            var groepenResponse = await api.GetAsync("/api/gebruiker-groepen-and-afdelingen");
            var eigenAfdelingenEnGroepen = groepenResponse.Ok
                ? await groepenResponse.JsonAsync<List<string>>() ?? []
                : [];

            Assert.IsFalse(
                eigenAfdelingenEnGroepen.Any(n => string.Equals(n.Trim(), VreemdeAfdeling.Trim(), StringComparison.OrdinalIgnoreCase)),
                $"The medewerker is a member of '{VreemdeAfdeling}'. Set TestSettings:TEST_NON_BEHEERDER_MEDEWERKER_VREEMDE_AFDELING " +
                "to an afdeling the medewerker does not belong to.");

            return new MedewerkerSessie(await loginContext.StorageStateAsync());
        }

        // Local Keycloak account: the first login page has its own username/password form next to the
        // "ICATT" (Azure AD) identity-provider button.
        private static async Task LogInViaKeycloakFormAsync(IPage page, string username, string password)
        {
            await page.GotoAsync("/api/challenge?returnUrl=%2F");

            var usernameInput = page.Locator("#username");
            await usernameInput.WaitForAsync(new() { Timeout = 30000 });
            await usernameInput.FillAsync(username);
            await page.Locator("#password").FillAsync(password);
            await page.Locator("#kc-login").ClickAsync();

            var uitloggen = page.GetByRole(AriaRole.Link, new() { Name = "Uitloggen" });
            var keycloakFout = page.Locator("#input-error, .kc-feedback-text, .pf-v5-c-alert__title").First;
            await uitloggen.Or(keycloakFout).First.WaitForAsync(new() { Timeout = 30000 });

            if (!await uitloggen.IsVisibleAsync())
            {
                throw new InvalidOperationException(
                    $"Keycloak login for '{username}' failed: '{(await keycloakFout.TextContentAsync())?.Trim()}' (url: {page.Url})");
            }
        }

        private async Task<TestContactverzoek> CreateContactverzoekVoorAfdelingAsync(string afdeling)
        {
            await Step($"Create contactverzoek assigned to afdeling '{afdeling}'");
            var (contactmomentUuid, nummer) = await TestDataHelper.CreateContactverzoekForAfdeling(UniekOnderwerp(), afdeling);
            return await RegisterAndResolveAsync(contactmomentUuid, nummer);
        }

        private async Task<TestContactverzoek> RegisterAndResolveAsync(Guid contactmomentUuid, string nummer)
        {
            RegisterCleanup(async () => await TestDataHelper.DeleteContactverzoekAsync(contactmomentUuid.ToString()));

            var internetaakUuid = await TestDataHelper.GetInternetaakUuidFromContactmomentAsync(contactmomentUuid);
            Assert.IsNotNull(internetaakUuid, "Internetaak UUID should be found");

            return new TestContactverzoek(contactmomentUuid, internetaakUuid.Value, nummer);
        }

        private async Task<List<string>> GetToegewezenActorUuidsAsync(TestContactverzoek cv)
        {
            var internetaak = await TestDataHelper.GetInternetaakByIdAsync(cv.InternetaakUuid);
            return (internetaak.ToegewezenAanActoren ?? []).Select(a => a.Uuid).Order().ToList();
        }

        private async Task AssertGeenToegangAsync(IAPIResponse response, string actie)
        {
            await Step($"Verify '{actie}' is rejected with 403");
            var body = await response.TextAsync();
            Assert.AreEqual(403, response.Status, $"'{actie}' should be forbidden for a medewerker of another afdeling. Response: {body}");
            StringAssert.Contains(body.ToLowerInvariant(), "geen toegang", $"'{actie}' should return the 'Geen toegang' problem details");
        }

        private async Task AssertToegestaanAsync(IAPIResponse response, string actie)
        {
            await Step($"Verify '{actie}' is allowed");
            Assert.IsTrue(response.Ok, $"'{actie}' should be allowed, but got {response.Status}: {await response.TextAsync()}");
        }

        private async Task AssertContactverzoekOngewijzigdAsync(TestContactverzoek cv, List<string> actorenVooraf)
        {
            await Step("Verify the contactverzoek is unchanged in OpenKlant");
            var internetaak = await TestDataHelper.GetInternetaakByIdAsync(cv.InternetaakUuid);
            Assert.AreEqual("te_verwerken", internetaak.Status, "Status must still be 'te_verwerken'");
            CollectionAssert.AreEqual(actorenVooraf,
                (internetaak.ToegewezenAanActoren ?? []).Select(a => a.Uuid).Order().ToList(),
                "Assigned actors must be unchanged");
        }

        private static object KlantcontactBody(Guid interneTaakId, Guid aanleidinggevendKlantcontactUuid, string inhoud) => new
        {
            klantcontactRequest = new
            {
                kanaal = "Telefoon",
                onderwerp = "E2E autorisatie #638",
                inhoud,
                indicatieContactGelukt = true,
                taal = "nld",
                vertrouwelijk = false,
                plaatsgevondenOp = DateTimeOffset.UtcNow
            },
            aanleidinggevendKlantcontactUuid,
            interneTaakId
        };

        private static string UniekOnderwerp() => $"Test_Autorisatie638_{Guid.NewGuid().ToString()[..8]}";

        private static string UniekeTekst(string soort) => $"E2E-638-{soort}-{Guid.NewGuid():N}";
    }
}
