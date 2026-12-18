using System.Text.RegularExpressions;

namespace SENGENSystem.Server.Features.Ojt
{
    public enum MoaLineKind { Paragraph, Heading, Item, Title, Centered, SubItem, Signatures, Acknowledgment }

    public sealed record MoaSpan(string Text, bool Bold);

    public sealed record MoaLine(MoaLineKind Kind, IReadOnlyList<MoaSpan> Spans);

    /// <summary>
    /// The MOA wording as plain text the Academic Head can replace with the school's own (OJT-11).
    /// <list type="bullet">
    ///   <item>Each non-blank line is a paragraph.</item>
    ///   <item>A line starting with <c>## </c> is a bold heading.</item>
    ///   <item>A line starting with <c># </c> is a bold heading in the middle; <c>~ </c> is plain text in the middle.</item>
    ///   <item>A line starting with a number and a period (<c>1. </c>) is an indented list item; <c>1.1 </c> goes under it.</item>
    ///   <item><c>**words**</c> are bold.</item>
    ///   <item><c>{Signatures}</c> and <c>{Acknowledgment}</c>, each alone on a line, print STI's signature and
    ///   notary blocks. Wording without <c>{Signatures}</c> gets the plain signature lines.</item>
    ///   <item><c>{Placeholder}</c> is replaced with the record's value (in bold when there is no <c>{Signatures}</c> line).</item>
    /// </list>
    /// The MOA number, the page header and the signature blocks stay part of the layout.
    /// </summary>
    public static partial class MoaTemplate
    {
        public const string Kind = "Moa";

        public const string Signatures = "Signatures";

        public const string Acknowledgment = "Acknowledgment";

        /// <summary>STI's layout: the paper's own signature blocks instead of the plain signature lines.</summary>
        public static bool UsesSchoolLayout(string text) =>
            text.Split('\n').Any(l => l.Trim() == "{" + Signatures + "}");

        /// <summary>The placeholders the wording may use, and what each one becomes.</summary>
        public static readonly IReadOnlyList<(string Key, string Meaning, string Sample)> Placeholders =
        [
            ("School", "The school's name (system settings)", "STI College Alaminos"),
            ("SchoolAddress", "The school's address (names on the papers)", "Alaminos City, Pangasinan"),
            ("SchoolAdministrator", "The School Administrator's name (names on the papers)", "Maria Cruz"),
            ("AcademicHead", "The Academic Head's name (names on the papers)", "Jose Garcia"),
            ("ExecutedOn", "The date the MOA is generated, as \"17th day of December 2026\"", "17th day of December 2026"),
            ("SigningPlace", "Where agreements are signed (names on the papers)", "Alaminos City, Pangasinan"),
            ("MoaNo", "The MOA number", "MOA-2026-0001"),
            ("HteName", "The establishment's name", "Alaminos City Hall"),
            ("HteAddress", "The establishment's address", "Poblacion, Alaminos City, Pangasinan"),
            ("HeadName", "Name of the establishment's head", "Juan Dela Cruz"),
            ("HeadTitle", "Title of the establishment's head", "City Administrator"),
            ("StudentName", "The trainee's full name", "Maria Santos Reyes"),
            ("StudentNo", "The trainee's student number", "2026-000123"),
            ("Program", "The trainee's program", "Information Technology Program"),
            ("RequiredHours", "The required OJT hours", "320"),
            ("Coordinator", "The HTE coordinator (or \"a coordinator the HTE designates\" when none was entered)", "Ana Lopez"),
            ("Today", "The date the MOA is generated", "December 17, 2026"),
            (Signatures, "The signature blocks, alone on a line", ""),
            (Acknowledgment, "The notary's acknowledgment, alone on a line", "")
        ];

        /// <summary>
        /// STI's own MOA (the school's "Attachment A" paper), with its fields in place of the sample
        /// company. An agreement between the school and the company: it names no student.
        /// </summary>
        public static readonly string Default = """
            # MEMORANDUM OF AGREEMENT
            **KNOW ALL MEN BY THESE PRESENTS:**
            This MEMORANDUM OF AGREEMENT (the “Agreement”) is made and executed on this {ExecutedOn} at {SigningPlace} by and between:
            **{School}**, a corporation duly organized and existing pursuant to the laws of the Republic of the Philippines with address and location at {SchoolAddress} represented herein by {SchoolAdministrator}, in his/her capacity as School Administrator, hereinafter referred to as “**STI**”
            ~ -and-
            **{HteName}**, a corporation duly organized and existing pursuant to the laws of the Republic of the Philippines with address and location at {HteAddress} represented herein by {HeadName}, in his/her capacity as {HeadTitle}, hereinafter referred to as the “**HOST COMPANY**”
            **STI** and **HOST COMPANY** are jointly referred to as the **“Parties”.**
            # WITNESSETH:
            **WHEREAS,** STI is a private educational institution which provides formal tertiary level educational training to its students with a view towards facilitating their eventual employment.
            **WHEREAS**, STI proposes that its students and graduates participate in and be exposed to events that will help promote and fulfill the above objective subject to the terms and conditions set forth in this Agreement.
            **WHEREAS**, HOST COMPANY has represented to STI that it has the requisite experience, expertise, manpower and capital to perform its obligations under this Agreement strictly and in accordance with its terms and conditions.
            **WHEREAS,** STI and HOST COMPANY intend to utilize their complementary strengths in order to promote technology in education, whenever applicable and justifiable;
            **WHEREAS,** STI and HOST COMPANY share a common vision and goal of improving the skills and training of young individuals to enhance their qualification for employment in the industry through a linkage program wherein HOST COMPANY provides training opportunities to STI students, as the case may be.
            **NOW, THEREFORE**, for and in consideration of the foregoing premises and the mutual covenants and undertakings provided hereunder, the parties have agreed as follows:
            # ARTICLE I
            # Responsibilities of STI
            STI shall:
            1. Designate an OJT Adviser who shall act for and on behalf of STI in all matters relevant and connected to the OJT Program. The scope of the OJT Adviser’s tasks include but are not limited to the following:
            1.1 Collaborate with the Host Company and the student trainee in the finalization of the OJT Training Plan. The OJT Training Plan should include competencies that the student trainee should acquire, corresponding tasks, schedule, and expectations;
            1.2 Monitor the progress of the training, requiring the student trainee to report their activities regularly;
            1.3 Observe the student trainee at work with the Host Company’s approval;
            1.4 Meet with OJT Supervisor and OJT Coordinator as needed; and
            1.5 Schedule deadlines for quarterly submissions of the student trainee’s reports.
            2. Endorse student trainee candidates through the OJT Coordinator for On-the-Job Training as requested by the HOST COMPANY;
            3. Ensure that the student trainee chosen by the HOST COMPANY has the necessary documents and insurance coverage; and
            4. Ensure the compliance of its members, particularly the student trainee, OJT Adviser, and OJT Coordinator to the OJT Course Policy;
            # ARTICLE II
            # Responsibilities of the HOST COMPANY
            The HOST COMPANY shall:
            1. Provide the OJT Coordinator with documents required to formalize their partnership with the school;
            2. Discuss requests and requirements with the OJT Coordinator;
            3. Facilitate the screening of potential student trainees endorsed by the OJT Coordinator;
            4. Execute a Training Contract with the qualified student trainees;
            5. Provide student trainees with adequate resources and a safe and secure workplace; and
            6. Assign an OJT Supervisor who will be directly involved in supervising the student trainee. He/she must hold a key position in the department where the student trainee is assigned and handle tasks similar to or related to the student trainee’s field of study.
            The scopes of the OJT Supervisor’s tasks include but are not limited to the following:
            6.1 Screen and select the endorsed student trainees;
            6.2 Discuss and finalize with the OJT Adviser and the student trainees the tasks, schedule, and expectations;
            6.3 Discuss with the student trainees the nature of the company, its goals and structure;
            6.4 Orient the student trainees on the technology or resources required to accomplish assigned tasks;
            6.5 Certify the student trainee’s Daily Time Record (DTR);
            6.6 Monitor, review, evaluate, and discuss with the student trainee the status of assigned tasks/ projects, at least once a week;
            6.7 Communicate regularly with the OJT Adviser to assess the performance of the student trainee throughout the on-site experience;
            6.8 Conduct the quarterly performance appraisal using the appropriate form and discuss the results with the student trainees;
            6.9 Submit the quarterly Performance Appraisal Form (PAF) and the DTR to the OJT Adviser as scheduled; and
            6.10 Conduct exit interview.
            7. Provide the student trainees with a Certificate of Completion not later than two (2) weeks after the completion of training;
            8. Transmit to STI the following documents at the end of the training period:
            8.1 Certificate of Completion;
            8.2 Duly accomplished Performance Appraisal Form (PAF); and
            8.3 Other pertinent reports, information, and/or documents which may be included for purposes of describing students performances.
            # ARTICLE III
            # Responsibilities and Undertakings of Both Parties
            STI and the HOST COMPANY mutually agree that:
            1. Neither party shall unlawfully discriminate against any student trainee on the basis of race, religion, sex, creed, age, national origin or disability;
            2. No employer-employee relationship exists between the HOST COMPANY and the student trainee;
            # ARTICLE IV
            # Waiver from Liability
            Each Party shall defend and hold harmless the other party, its officers, employees, agents, representatives, subsidiaries, and affiliates from and against any liabilities, damages, claims, suits of all kinds, and costs and expenses arising from the unintentional breach by such Party of its obligations under this Agreement, except if such breach resulted in liabilities, damages, claims, suits, costs, and expenses and are due to the gross negligence or intentional breach by a Party to this Agreement. Notwithstanding the foregoing, neither Party shall be held liable to the other for loss of profits, damages of all kinds arising therefrom.
            # ARTICLE V
            # Confidentiality
            Either of the Parties shall not disclose to, or use to its own benefit or permit the use by its student trainees, employees, representatives or by any third parties for their benefit any Confidential Information except strictly on a need-to-know basis and as may be necessary for the performance by said Party’s obligations under this Agreement. The Parties shall take all necessary precautions to prevent any unauthorized disclosure or use of Confidential Information by any of its employees, agents, representatives or third parties. Pursuant to this Confidential Agreement, “Confidential Information” is understood and treated as business and technical information or data, which either Party may have furnished the other in connection with this Agreement.
            The obligation of confidentiality and restricted use of Confidential Information shall survive the termination of this Agreement for a period of one (1) year from the date of its termination.
            # ARTICLE VI
            # Effectivity & Duration of Agreement
            This Memorandum of Agreement shall commence upon signing of the parties involved and shall be valid for a period of one (1) year thereafter. It shall also become renewable upon mutual agreement by all parties, unless otherwise sooner revoked, cancelled, or terminated by either party for violation of the conditions above set forth.
            Either party may terminate this Agreement by giving at least ONE (1) MONTH prior written notice to the other party. In any case, the student trainee shall be allowed to complete their training with the HOST COMPANY.
            IN WITNESS WHEREOF, the parties hereunto affixed their signatures on the ___ day of ________, ________ at ______________, Philippines.
            {Signatures}
            {Acknowledgment}
            """.Replace("\r\n", "\n");

        /// <summary>
        /// The short wording used before the school's paper was added. Kept only so an MOA issued
        /// with it, before each MOA kept its own copy, still prints as it was signed.
        /// </summary>
        public const string Legacy =
            "## KNOW ALL MEN BY THESE PRESENTS:\n" +
            "This Memorandum of Agreement is entered into by and between {School}, hereinafter referred to as the SCHOOL, and " +
            "{HteName}, with address at {HteAddress}, represented by its {HeadTitle}, {HeadName}, hereinafter referred to as the " +
            "HOST TRAINING ESTABLISHMENT (HTE).\n" +
            "The SCHOOL endorses {StudentName}, student no. {StudentNo}, of the {Program}, to undergo on-the-job training at the " +
            "HTE for a total of {RequiredHours} hours, under the supervision of {Coordinator}.\n" +
            "## THE HTE AGREES TO:\n" +
            "1. Provide the trainee with work assignments related to the program and a safe place to train.\n" +
            "2. Designate a coordinator who will guide the trainee and sign the trainee's daily time record.\n" +
            "3. Evaluate the trainee's performance at the end of the training and issue a certificate of completion.\n" +
            "4. Inform the SCHOOL promptly of any problem, absence, or misconduct of the trainee.\n" +
            "## THE SCHOOL AGREES TO:\n" +
            "1. Ensure that the trainee is officially enrolled in the OJT subject for the term.\n" +
            "2. Monitor the trainee's attendance and daily journal through its OJT coordinator.\n" +
            "3. Require the trainee to observe the HTE's rules, policies and confidentiality.\n" +
            "The trainee is not an employee of the HTE. This agreement takes effect upon signing and remains in force until the " +
            "trainee completes the required hours, unless terminated earlier by either party with notice.";

        /// <summary>Wording saved before the rename may still say {Supervisor}; it means the coordinator.</summary>
        private static string Key(Match placeholder) =>
            placeholder.Groups[1].Value is var key && key == "Supervisor" ? "Coordinator" : key;

        [GeneratedRegex(@"\{([A-Za-z]+)\}")]
        private static partial Regex PlaceholderPattern();

        [GeneratedRegex(@"^\d{1,2}\.\s")]
        private static partial Regex ItemPattern();

        [GeneratedRegex(@"^\d{1,2}\.\d{1,2}\s")]
        private static partial Regex SubItemPattern();

        /// <summary>Why the text cannot be saved, or null when it can.</summary>
        public static string? Validate(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "The MOA wording cannot be empty.";
            if (text.Length > Domain.OjtTemplate.MaxTextLength) return $"The MOA wording is longer than {Domain.OjtTemplate.MaxTextLength:N0} characters.";
            var known = Placeholders.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
            var unknown = PlaceholderPattern().Matches(text).Select(Key)
                .Where(k => !known.Contains(k)).Distinct().ToList();
            if (unknown.Count > 0)
            {
                return $"Unknown placeholder{(unknown.Count == 1 ? "" : "s")}: {string.Join(", ", unknown.Select(k => "{" + k + "}"))}. "
                    + "Check the spelling (capital letters count).";
            }
            foreach (var block in new[] { Signatures, Acknowledgment })
            {
                var token = "{" + block + "}";
                var lines = text.Split('\n').Where(l => l.Contains(token, StringComparison.Ordinal)).ToList();
                if (lines.Count > 1 || lines.Any(l => l.Trim() != token)) return $"Put {token} once, alone on its own line.";
            }
            return null;
        }

        /// <summary>The template's lines with every placeholder filled in.</summary>
        public static IReadOnlyList<MoaLine> Fill(string text, IReadOnlyDictionary<string, string> values)
        {
            var lines = new List<MoaLine>();
            var boldValues = !UsesSchoolLayout(text);
            foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                if (line is "{" + Signatures + "}" or "{" + Acknowledgment + "}")
                {
                    lines.Add(new MoaLine(line[1] == 'S' ? MoaLineKind.Signatures : MoaLineKind.Acknowledgment, []));
                    continue;
                }
                var kind = MoaLineKind.Paragraph;
                if (line.StartsWith("# ", StringComparison.Ordinal) || line.StartsWith("~ ", StringComparison.Ordinal))
                {
                    kind = line[0] == '#' ? MoaLineKind.Title : MoaLineKind.Centered;
                    line = line[2..].Trim();
                    if (line.Length == 0) continue;
                }
                else if (line.StartsWith("## ", StringComparison.Ordinal) || line == "##")
                {
                    kind = MoaLineKind.Heading;
                    line = line.Length > 2 ? line[3..].Trim() : string.Empty;
                    if (line.Length == 0) continue;
                }
                else if (ItemPattern().IsMatch(line))
                {
                    kind = MoaLineKind.Item;
                }
                else if (SubItemPattern().IsMatch(line))
                {
                    kind = MoaLineKind.SubItem;
                }
                lines.Add(new MoaLine(kind, Spans(line, values, boldValues)));
            }
            return lines;
        }

        private static List<MoaSpan> Spans(string line, IReadOnlyDictionary<string, string> values, bool boldValues)
        {
            var spans = new List<MoaSpan>();
            // Odd parts sit between a pair of ** marks; an unpaired mark is printed as typed.
            var parts = line.Split("**");
            for (var i = 0; i < parts.Length; i++)
            {
                var unpaired = i % 2 == 1 && i == parts.Length - 1;
                var bold = i % 2 == 1 && !unpaired;
                var part = unpaired ? "**" + parts[i] : parts[i];
                var at = 0;
                foreach (Match m in PlaceholderPattern().Matches(part))
                {
                    if (m.Index > at) spans.Add(new MoaSpan(part[at..m.Index], bold));
                    spans.Add(values.TryGetValue(Key(m), out var value)
                        ? new MoaSpan(value, bold || boldValues)
                        : new MoaSpan(m.Value, bold));
                    at = m.Index + m.Length;
                }
                if (at < part.Length) spans.Add(new MoaSpan(part[at..], bold));
            }
            return spans;
        }

        public static IReadOnlyDictionary<string, string> SampleValues() =>
            Placeholders.ToDictionary(p => p.Key, p => p.Sample, StringComparer.Ordinal);
    }
}
