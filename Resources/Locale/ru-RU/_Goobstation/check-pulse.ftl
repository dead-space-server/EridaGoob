check-pulse-alive = {CAPITALIZE(THE($target))} имеет ровный пульс.

check-pulse-critical = {CAPITALIZE(POSS-ADJ($target))} пульс слабый. {CAPITALIZE(SUBJECT($target))} в критическом состоянии.

check-pulse-dead = {CAPITALIZE(THE($target))} не имеет пульса. {CAPITALIZE(SUBJECT($target))} { GENDER($target) ->
    [male] мёртв
    [female] мертва
    [neuter] мертво
   *[other] мертвы
}.

check-pulse-interaction = Проверить пульс

check-pulse-start = Вы начинаете прощупывать пульс ({THE($target)})...
