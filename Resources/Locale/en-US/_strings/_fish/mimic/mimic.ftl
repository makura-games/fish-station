roles-antag-mimic-name = Mimic
roles-antag-mimic-objective = Ambush unsuspecting crew members, devour corpses, and spread your kind.

ghost-role-information-mimic-name = Mimic
ghost-role-information-mimic-description = Ambush crew members who try to use you! Bite to drain stamina and devour corpses to heal.

ghost-role-information-mimic-prime-name = Prime Mimic
ghost-role-information-mimic-prime-description = An apex mimic! Disguise yourself as station objects, pounce on unsuspecting prey, devour corpses, and convert nearby objects into lesser mimics.

mimic-disguise-invalid-target = You cannot copy the appearance of that object!
mimic-disguise-success = You disguise yourself as { $target }.
mimic-reproduce-limit-reached = You cannot create any more mimics!
mimic-reproduce-no-targets = There are no suitable storages or vending machines nearby to convert.
mimic-reproduce-success = You convert { $target } into a mimic!

ent-FishMobMimic = mimic
    .desc = Surprise.
    .suffix = Fish

ent-FishMobMimicPrime = prime mimic
    .desc = Surprise.
    .suffix = Fish

ent-FishMindRoleGhostRoleMimic = mimic role
    .desc = { ent-BaseMindRoleAntag.desc }
    .suffix = Fish

ent-FishActionMimicJump = pounce
    .desc = Leap toward a target location, knocking down and biting the first creature you hit.
    .suffix = Fish

ent-FishActionMimicJumpWeak = weak pounce
    .desc = Leap a short distance toward a target location, knocking down and biting the first creature you hit.
    .suffix = Fish

ent-FishActionMimicDisguise = copy appearance
    .desc = Disguise yourself as a nearby storage or vending machine.
    .suffix = Fish

ent-FishActionMimicReproduce = reproduce
    .desc = Convert a random nearby storage or vending machine into a lesser mimic.
    .suffix = Fish
