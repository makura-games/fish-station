using Robust.Shared.GameStates;

namespace Content.Shared._Fish.Silicons.Bots.Components;

/// <summary>
/// Fish: маркер офицера Бипски. Отдельного состояния не хранит: изменённый EMAG-режим
/// определяется по <see cref="Content.Shared.Emag.Components.EmaggedComponent"/>, как у HugBot.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class FishBeepskyComponent : Component;
