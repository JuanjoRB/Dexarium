#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "../../ui_state.h"
int main(void){
    for(int tab=0;tab<4;tab++){
        assert(adjacentTab(adjacentTab(tab,1),-1)==tab);
        assert(adjacentTab(adjacentTab(tab,-1),1)==tab);
    }
    assert(adjacentTab(0,-1)==3 && adjacentTab(3,1)==0);
    assert(!transferChoice(false,-1) && transferChoice(false,1));
    assert(!transferChoice(true,-1) && transferChoice(true,1));
    assert(transferChoice(true,0) && !transferChoice(false,0));
    char line[64];
    headerInfo(line,sizeof line,20,0);
    assert(strstr(line,LINK_VERSION) && strstr(line,"20 titles"));
    assert(strlen(line)>=5 && line[strlen(line)-3]==':');
    headerInfo(line,sizeof line,-1,0);assert(strstr(line,"0 titles"));
    puts("Passed shoulder-tab direction, wrapping and header formatting checks");
}
