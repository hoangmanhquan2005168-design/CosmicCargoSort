using System;
using UnityEngine;

namespace CosmicCargo.Popups
{
    public sealed class PopupAction
    {
        public string Label { get; }
        public Action Invoke { get; }
        internal bool CloseOnInvoke { get; }

        public PopupAction(string label, Action callback = null, bool closeOnInvoke = true)
        {
            Label = string.IsNullOrWhiteSpace(label) ? throw new ArgumentException("Provide a button label.", nameof(label)) : label;
            Invoke = callback;
            CloseOnInvoke = closeOnInvoke;
        }
    }

    public sealed class PopupRequest
    {
        public string Id { get; }
        public PopupFamily Family { get; }
        public string Title { get; }
        public string Message { get; }
        public string Value { get; }
        public string Detail { get; }
        public Sprite Hero { get; }
        public Sprite ValueIcon { get; }
        public PopupAction Primary { get; }
        public PopupAction Secondary { get; }
        public PopupPriority Priority { get; }
        public bool ShowClose { get; }
        public bool DismissOnBackdrop { get; }
        public bool AllowBack { get; }
        internal Action<RectTransform> BuildContent { get; }
        internal float ContentHeight { get; }
        internal Sprite TitleArtwork { get; }

        public PopupRequest(string id, PopupFamily family, string title, string message, PopupAction primary,
            PopupAction secondary = null, PopupPriority priority = PopupPriority.Normal, Sprite hero = null,
            string value = null, string detail = null, Sprite valueIcon = null, bool showClose = true,
            bool dismissOnBackdrop = false, bool allowBack = true,
            Action<RectTransform> buildContent = null, float contentHeight = 0, Sprite titleArtwork = null)
        {
            Id = string.IsNullOrWhiteSpace(id) ? throw new ArgumentException("Provide a stable popup ID.", nameof(id)) : id;
            Family = family;
            Title = title ?? "";
            Message = message ?? "";
            Primary = primary ?? throw new ArgumentNullException(nameof(primary));
            Secondary = secondary;
            Priority = priority;
            Hero = hero;
            Value = value;
            Detail = detail;
            ValueIcon = valueIcon;
            ShowClose = showClose;
            DismissOnBackdrop = dismissOnBackdrop;
            AllowBack = allowBack;
            BuildContent = buildContent;
            ContentHeight = Mathf.Max(0, contentHeight);
            TitleArtwork = titleArtwork;
        }
    }
}
