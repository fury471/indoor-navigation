using System.Linq;
using IndoorNavigation.Core.Ports;
using IndoorNavigation.Core.Session;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndoorNavigation.UI.Screens
{
    /// <summary>
    /// 3b · Finding matches and 3 · Clarifying question (blueprint p. 5 and the glossary, build 26):
    /// - 3b: the request as the visitor's bubble (and their answer, when they gave one), dots that move,
    ///   two grey placeholder cards and "Usually takes a few seconds"; Cancel is always there.
    /// - 3: "One quick question" with the question and its one-line reason ("Asked only when the answer
    ///   changes the result"); one tap per answer, and "Not sure, show both" is always there; or type a
    ///   detail into the field instead ("such as the connector type").
    /// - After Refine search: the words kept and the field for a detail.
    /// Back returns to the request, as Cancel does.
    /// </summary>
    public sealed class ClarifyPresenter : ScreenPresenter
    {
        private const int DotCount = 3;
        private const long DotMilliseconds = 300;

        private readonly VisualElement requestBubble;
        private readonly Label request;
        private readonly VisualElement answerBubble;
        private readonly Label answer;
        private readonly VisualElement loading;
        private readonly VisualElement skeletons;
        private readonly VisualElement questionGroup;
        private readonly Label question;
        private readonly Label questionReason;
        private readonly VisualElement options;
        private readonly VisualElement refineGroup;
        private readonly Label takes;
        private readonly Button cancel;
        private readonly VisualElement detailsRow;
        private readonly TextField details;
        private readonly VisualElement[] dots = new VisualElement[DotCount];
        private readonly IVisualElementScheduledItem dotTick;
        private int dotOn;
        private SearchAnswer renderedAnswer;

        public ClarifyPresenter(VisualElement root, AppSession session) : base(root, session)
        {
            requestBubble = Find<VisualElement>("request-bubble");
            request = Find<Label>("request");
            answerBubble = Find<VisualElement>("answer-bubble");
            answer = Find<Label>("answer");
            loading = Find<VisualElement>("loading");
            skeletons = Find<VisualElement>("skeletons");
            questionGroup = Find<VisualElement>("question-group");
            question = Find<Label>("question");
            questionReason = Find<Label>("question-reason");
            options = Find<VisualElement>("options");
            refineGroup = Find<VisualElement>("refine-group");
            takes = Find<Label>("takes");
            cancel = Find<Button>("cancel");
            detailsRow = Find<VisualElement>("details-row");
            details = Find<TextField>("details");
            ConfigureInput(details);

            Button back = Find<Button>("back");
            back.Add(new NavigationIcon("back", NavigationIcon.Ink));
            back.clicked += () => { DismissKeyboard(Root); Session.CancelSearch(); };
            cancel.clicked += () => { DismissKeyboard(Root); Session.CancelSearch(); };
            Find<VisualElement>("question-icon").Add(new NavigationIcon("question", NavigationIcon.Accent));
            Button send = Find<Button>("send");
            send.Add(new NavigationIcon("send", NavigationIcon.White));
            send.clicked += SendDetails;
            details.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                SendDetails();
                e.StopPropagation();
            });

            VisualElement dotRow = Find<VisualElement>("dots");
            for (int i = 0; i < DotCount; i++)
            {
                dots[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                dots[i].AddToClassList("dot");
                dotRow.Add(dots[i]);
            }

            for (int i = 0; i < 2; i++) skeletons.Add(Skeleton());
            dotTick = Root.schedule.Execute(() =>
            {
                dotOn = (dotOn + 1) % DotCount;
                for (int i = 0; i < DotCount; i++) dots[i].EnableInClassList("dot--on", i == dotOn);
            }).Every(DotMilliseconds);
            dotTick.Pause();
        }

        public override void Render()
        {
            request.text = Session.RequestText ?? "";
            SetVisible(requestBubble, !string.IsNullOrEmpty(request.text));
            bool searching = Session.Searching;
            bool asking = !searching && Session.Answer != null && Session.Answer.Kind == SearchAnswerKind.Question;
            bool refining = !searching && Session.Refining;

            answer.text = Session.LastAnswerText ?? "";
            SetVisible(answerBubble, searching && !string.IsNullOrEmpty(Session.LastAnswerText));
            SetVisible(loading, searching);
            SetVisible(skeletons, searching);
            SetVisible(takes, searching);
            SetVisible(cancel, searching);
            if (searching) dotTick.Resume();
            else dotTick.Pause();

            SetVisible(questionGroup, asking);
            SetVisible(options, asking);
            SetVisible(refineGroup, refining);
            SetVisible(detailsRow, asking || refining);
            details.textEdition.placeholder = asking ? "Or add details" : "Add a detail";

            if (!asking)
            {
                renderedAnswer = null;
                return;
            }

            if (renderedAnswer == Session.Answer) return;
            renderedAnswer = Session.Answer;
            question.text = Session.Answer.Text;
            questionReason.text = Session.Answer.QuestionReason ?? "";
            SetVisible(questionReason, Session.Answer.QuestionReason != null);
            options.Clear();
            var labels = Session.Answer.Options.ToList();
            if (!labels.Contains(AppSession.NotSureOption)) labels.Add(AppSession.NotSureOption);
            for (int i = 0; i < labels.Count; i++)
            {
                string option = labels[i];
                Button row = ListRows.Row(options, null, option, null, () =>
                {
                    DismissKeyboard(Root);
                    RunAsync(Session.AnswerQuestionAsync(option));
                });
                if (i == 0) row.AddToClassList("list-row--first");
            }
        }

        private void SendDetails()
        {
            string text = details.value;
            if (string.IsNullOrWhiteSpace(text)) return;
            details.SetValueWithoutNotify("");
            DismissKeyboard(Root);
            RunAsync(Session.AnswerQuestionAsync(text));
        }

        /// <summary>A grey placeholder card while results load (the glossary: "dots and grey placeholder cards").</summary>
        private static VisualElement Skeleton()
        {
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("row");
            card.AddToClassList("card");
            card.AddToClassList("skeleton-card");
            var tile = new VisualElement();
            tile.AddToClassList("skeleton-tile");
            card.Add(tile);
            var lines = new VisualElement();
            lines.AddToClassList("skeleton-lines");
            foreach (string width in new[] { "skeleton-line--long", "skeleton-line--short", "skeleton-line--mid" })
            {
                var line = new VisualElement();
                line.AddToClassList("skeleton-line");
                line.AddToClassList(width);
                lines.Add(line);
            }

            card.Add(lines);
            return card;
        }
    }
}
