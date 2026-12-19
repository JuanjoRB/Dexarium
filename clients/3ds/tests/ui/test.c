#include <assert.h>
#include <stdio.h>
#include <string.h>
#include "../../ui_state.h"
int main(void){
    for(int tab=0;tab<3;tab++){
        assert(adjacentTab(adjacentTab(tab,1),-1)==tab);
        assert(adjacentTab(adjacentTab(tab,-1),1)==tab);
    }
    assert(adjacentTab(0,-1)==2 && adjacentTab(2,1)==0);
    char line[64];
    headerInfo(line,sizeof line,20,0);
    assert(strstr(line,LINK_VERSION) && strstr(line,"20 titles"));
    assert(strlen(line)>=5 && line[strlen(line)-3]==':');
    headerInfo(line,sizeof line,-1,0);assert(strstr(line,"0 titles"));
    puts("Passed shoulder-tab direction, wrapping and header formatting checks");
}
